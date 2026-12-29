using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TransportManager.Modules.Fleet;

public sealed record VehicleOption(Guid Id, string Plate, string Type, decimal PayloadKg, decimal VolumeCbm, bool Busy)
{
    public override string ToString() => $"{Plate} · {Type}";
}
public sealed record DriverOption(Guid Id, string FullName, string Phone, Guid? DefaultVehicleId, bool Busy)
{
    public override string ToString() => FullName;
}
public sealed record VehicleRow(Vehicle V, decimal? AvgConsumption, DateOnly? NextMaintenance);
public sealed record DriverRow(Driver D, string? VehiclePlate, bool HasAccount, int TripsThisMonth);
public sealed record FuelRow(Guid Id, string Plate, DateTime At, decimal Liters, decimal Amount, int OdometerKm, string? Station, decimal? Consumption, decimal Norm);
public sealed record MaintenanceRow(Guid Id, string Plate, DateOnly Date, string Content, string? Garage, decimal Cost, int? OdometerKm, DateOnly? NextDate, int? NextKm);
public sealed record ExpiryItem(string Subject, string What, DateOnly Date, int DaysLeft);

public sealed class FleetService(IAppDbFactory dbf, ICurrentUser me, IClock clock)
{
    public static string StatusName(VehicleStatus s) => s switch { VehicleStatus.Active => "Đang hoạt động", VehicleStatus.Maintenance => "Đang bảo dưỡng", _ => "Ngừng dùng" };
    public static string StatusName(DriverStatus s) => s switch { DriverStatus.Active => "Đang làm việc", DriverStatus.OnLeave => "Đang nghỉ", _ => "Đã nghỉ việc" };
    public static readonly string[] Types = ["Xe van 1T", "Xe tải 1,25T", "Xe tải 2,5T", "Xe tải 5T", "Xe tải 8T", "Xe tải 15T", "Xe lạnh 5T", "Đầu kéo 40ft", "Đầu kéo 20ft"];

    /// <summary>Xe và tài xế, đánh dấu ai đang bận trong khung giờ.</summary>
    public async Task<(List<VehicleOption> Vehicles, List<DriverOption> Drivers)> OptionsAsync(DateTime fromUtc, DateTime toUtc, Guid? exceptTrip = null, CancellationToken ct = default)
    {
        me.Require(Permissions.DispatchView);
        await using var db = dbf.Create();
        var busy = await db.Set<Trip>().AsNoTracking().Where(t => t.Id != exceptTrip && t.Status <= TripStatus.InProgress && t.PlannedStart < toUtc && t.PlannedEnd > fromUtc).Select(t => new { t.VehicleId, t.DriverId }).ToListAsync(ct);
        var bv = busy.Select(b => b.VehicleId).ToHashSet(); var bd = busy.Select(b => b.DriverId).ToHashSet();
        var v = await db.Set<Vehicle>().AsNoTracking().Where(x => x.Status == VehicleStatus.Active).OrderBy(x => x.PayloadKg).ThenBy(x => x.Plate).ToListAsync(ct);
        var d = await db.Set<Driver>().AsNoTracking().Where(x => x.Status == DriverStatus.Active).OrderBy(x => x.FullName).ToListAsync(ct);
        return (v.Select(x => new VehicleOption(x.Id, x.Plate, x.Type, x.PayloadKg, x.VolumeCbm, bv.Contains(x.Id))).OrderBy(x => x.Busy).ToList(),
            d.Select(x => new DriverOption(x.Id, x.FullName, x.Phone, x.DefaultVehicleId, bd.Contains(x.Id))).OrderBy(x => x.Busy).ToList());
    }

    public async Task<List<VehicleRow>> VehiclesAsync(string? search = null, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.FleetManage, Permissions.DispatchView);
        await using var db = dbf.Create();
        var q = db.Set<Vehicle>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search)) { var p = $"%{search.Trim()}%"; q = q.Where(v => EF.Functions.ILike(v.Plate, p) || EF.Functions.ILike(v.Type, p)); }
        var list = await q.OrderBy(v => v.Status).ThenBy(v => v.Plate).ToListAsync(ct);
        var fuel = await db.Set<FuelLog>().AsNoTracking().OrderBy(f => f.OdometerKm).Select(f => new { f.VehicleId, f.OdometerKm, f.Liters }).ToListAsync(ct);
        var next = await db.Set<Maintenance>().AsNoTracking().Where(m => m.NextDate != null).GroupBy(m => m.VehicleId).Select(g => new { g.Key, Next = g.Max(m => m.NextDate) }).ToDictionaryAsync(x => x.Key, x => x.Next, ct);
        return list.Select(v => new VehicleRow(v, Consumption(fuel.Where(f => f.VehicleId == v.Id).Select(f => (f.OdometerKm, f.Liters)).ToList()), next.GetValueOrDefault(v.Id))).ToList();
    }

    /// <summary>Lít / 100 km theo phương pháp đổ đầy: bỏ lít của lần đổ đầu, chia cho quãng đường từ lần đầu đến lần cuối.</summary>
    public static decimal? Consumption(IReadOnlyList<(int Km, decimal Liters)> logs)
    {
        if (logs.Count < 2) return null;
        var km = logs[^1].Km - logs[0].Km;
        return km <= 0 ? null : Math.Round(logs.Skip(1).Sum(l => l.Liters) * 100 / km, 1);
    }

    public async Task SaveVehicleAsync(Vehicle m, CancellationToken ct = default)
    {
        me.Require(Permissions.FleetManage);
        new Guard().NotEmpty(m.Plate, "Plate", "Biển số").NotEmpty(m.Type, "Type", "Loại xe").Require(m.PayloadKg > 0, "PayloadKg", "Nhập tải trọng.").Require(m.VolumeCbm >= 0 && m.FuelNorm >= 0 && m.OdometerKm >= 0, "OdometerKm", "Số liệu không được âm.").ThrowIfInvalid();
        await using var db = dbf.Create();
        var plate = m.Plate.Trim().ToUpperInvariant();
        if (await db.Set<Vehicle>().AnyAsync(x => x.Plate == plate && x.Id != m.Id, ct)) throw new ValidationException("Biển số đã tồn tại.");
        var e = await db.Set<Vehicle>().FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (e is null) { e = new Vehicle(); db.Set<Vehicle>().Add(e); }
        e.Plate = plate; e.Type = m.Type.Trim(); e.Brand = TextUtil.Trim(m.Brand); e.Year = m.Year; e.PayloadKg = m.PayloadKg; e.VolumeCbm = m.VolumeCbm; e.IsReefer = m.IsReefer; e.Status = m.Status; e.OdometerKm = m.OdometerKm; e.FuelNorm = m.FuelNorm;
        e.InspectionExpiry = m.InspectionExpiry; e.InsuranceExpiry = m.InsuranceExpiry; e.BadgeExpiry = m.BadgeExpiry; e.Note = TextUtil.Trim(m.Note);
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<DriverRow>> DriversAsync(string? search = null, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.FleetManage, Permissions.DispatchView);
        var month = VnTime.ToUtc(new DateOnly(clock.Today.Year, clock.Today.Month, 1), TimeOnly.MinValue);
        await using var db = dbf.Create();
        var q = db.Set<Driver>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search)) { var p = $"%{TextUtil.Normalize(search)}%"; q = q.Where(d => EF.Functions.ILike(EF.Functions.Unaccent(d.FullName), p) || EF.Functions.ILike(d.Phone, p) || EF.Functions.ILike(d.Code, p)); }
        return await q.OrderBy(d => d.Status).ThenBy(d => d.FullName).Select(d => new DriverRow(d, db.Set<Vehicle>().Where(v => v.Id == d.DefaultVehicleId).Select(v => v.Plate).FirstOrDefault(),
            db.Set<AppUser>().Any(u => u.DriverId == d.Id && u.IsActive), db.Set<Trip>().Count(t => t.DriverId == d.Id && t.Status == TripStatus.Completed && t.CompletedAt >= month))).ToListAsync(ct);
    }

    public async Task<Guid> SaveDriverAsync(Driver m, CancellationToken ct = default)
    {
        me.Require(Permissions.FleetManage);
        new Guard().NotEmpty(m.Code, "Code", "Mã tài xế").NotEmpty(m.FullName, "FullName", "Họ tên").NotEmpty(m.Phone, "Phone", "Điện thoại").ThrowIfInvalid();
        await using var db = dbf.Create();
        var code = m.Code.Trim().ToUpperInvariant();
        if (await db.Set<Driver>().AnyAsync(x => x.Code == code && x.Id != m.Id, ct)) throw new ValidationException("Mã tài xế đã tồn tại.");
        var e = await db.Set<Driver>().FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (e is null) { e = new Driver(); db.Set<Driver>().Add(e); }
        e.Code = code; e.FullName = m.FullName.Trim(); e.Phone = TextUtil.Phone(m.Phone)!; e.LicenseNo = TextUtil.Trim(m.LicenseNo); e.LicenseClass = TextUtil.Trim(m.LicenseClass); e.LicenseExpiry = m.LicenseExpiry; e.HealthCheckExpiry = m.HealthCheckExpiry;
        e.DefaultVehicleId = m.DefaultVehicleId; e.Status = m.Status; e.Note = TextUtil.Trim(m.Note);
        await db.SaveChangesAsync(ct);
        return e.Id;
    }

    public async Task<PagedResult<FuelRow>> FuelAsync(Guid? vehicleId, int page, int pageSize = 40, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.FleetManage, Permissions.DispatchView);
        await using var db = dbf.Create();
        var q = db.Set<FuelLog>().AsNoTracking();
        if (vehicleId is { } v) q = q.Where(f => f.VehicleId == v);
        var r = await q.OrderByDescending(f => f.At).Select(f => new
        {
            f.Id, f.Vehicle!.Plate, f.At, f.Liters, f.Amount, f.OdometerKm, f.Station, f.Vehicle.FuelNorm,
            Prev = db.Set<FuelLog>().Where(p => p.VehicleId == f.VehicleId && p.OdometerKm < f.OdometerKm).Max(p => (int?)p.OdometerKm)
        }).ToPagedAsync(page, pageSize, ct);
        return new PagedResult<FuelRow>(r.Items.Select(f => new FuelRow(f.Id, f.Plate, f.At, f.Liters, f.Amount, f.OdometerKm, f.Station, f.Prev is { } p ? Math.Round(f.Liters * 100 / (f.OdometerKm - p), 1) : null, f.FuelNorm)).ToList(), r.Total, r.Page, r.PageSize);
    }

    public async Task AddFuelAsync(FuelLog m, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        if (me.IsDriver)
        {
            var d = me.RequireDriver();
            var t = await db.Set<Trip>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == m.TripId && x.DriverId == d, ct) ?? throw new NotFoundException("chuyến");
            m.VehicleId = t.VehicleId ?? throw new AppException("Chuyến không dùng xe của công ty.");
        }
        else me.Require(Permissions.FleetManage);
        new Guard().Require(m.Liters is > 0 and <= 2000, "Liters", "Số lít không hợp lệ.").Require(m.Amount > 0, "Amount", "Nhập số tiền.").Require(m.OdometerKm > 0, "OdometerKm", "Nhập số km trên đồng hồ.").ThrowIfInvalid();
        var v = await db.Set<Vehicle>().FirstOrDefaultAsync(x => x.Id == m.VehicleId, ct) ?? throw new ValidationException("Chọn xe.");
        var last = await db.Set<FuelLog>().Where(f => f.VehicleId == v.Id && f.At <= m.At).MaxAsync(f => (int?)f.OdometerKm, ct);
        if (m.OdometerKm <= last) throw new ValidationException($"Số km phải lớn hơn lần đổ trước ({last:N0} km).");
        db.Set<FuelLog>().Add(new FuelLog { VehicleId = v.Id, TripId = m.TripId, At = m.At, Liters = m.Liters, Amount = Money.Round(m.Amount), OdometerKm = m.OdometerKm, Station = TextUtil.Trim(m.Station) });
        if (v.OdometerKm < m.OdometerKm) v.OdometerKm = m.OdometerKm;
        await db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<MaintenanceRow>> MaintenanceAsync(Guid? vehicleId, int page, int pageSize = 40, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.FleetManage, Permissions.DispatchView);
        await using var db = dbf.Create();
        var q = db.Set<Maintenance>().AsNoTracking();
        if (vehicleId is { } v) q = q.Where(m => m.VehicleId == v);
        return await q.OrderByDescending(m => m.Date).Select(m => new MaintenanceRow(m.Id, m.Vehicle!.Plate, m.Date, m.Content, m.Garage, m.Cost, m.OdometerKm, m.NextDate, m.NextKm)).ToPagedAsync(page, pageSize, ct);
    }

    public async Task AddMaintenanceAsync(Maintenance m, CancellationToken ct = default)
    {
        me.Require(Permissions.FleetManage);
        new Guard().NotEmpty(m.Content, "Content", "Nội dung").Require(m.Cost >= 0, "Cost", "Chi phí không được âm.").Require(m.VehicleId != Guid.Empty, "VehicleId", "Chọn xe.").Require(m.NextDate is null || m.NextDate > m.Date, "NextDate", "Lần sau phải sau ngày bảo dưỡng.").ThrowIfInvalid();
        await using var db = dbf.Create();
        db.Set<Maintenance>().Add(new Maintenance { VehicleId = m.VehicleId, Date = m.Date, Content = m.Content.Trim(), Garage = TextUtil.Trim(m.Garage), Cost = m.Cost, OdometerKm = m.OdometerKm, NextDate = m.NextDate, NextKm = m.NextKm });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Giấy tờ xe, bằng lái, khám sức khoẻ, bảo dưỡng hết hạn hoặc sắp hết hạn.</summary>
    public async Task<List<ExpiryItem>> ExpiriesAsync(int days = 30, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.FleetManage, Permissions.DispatchView);
        await using var db = dbf.Create();
        return await ExpiriesAsync(db, clock.Today, days, ct);
    }

    internal static async Task<List<ExpiryItem>> ExpiriesAsync(IAppDb db, DateOnly today, int days, CancellationToken ct)
    {
        var limit = today.AddDays(days);
        var list = new List<ExpiryItem>();
        void Add(string s, string w, DateOnly? d) { if (d is { } x && x <= limit) list.Add(new ExpiryItem(s, w, x, x.DayNumber - today.DayNumber)); }
        foreach (var v in await db.Set<Vehicle>().AsNoTracking().Where(v => v.Status != VehicleStatus.Inactive).ToListAsync(ct)) { Add($"Xe {v.Plate}", "Đăng kiểm", v.InspectionExpiry); Add($"Xe {v.Plate}", "Bảo hiểm", v.InsuranceExpiry); Add($"Xe {v.Plate}", "Phù hiệu", v.BadgeExpiry); }
        foreach (var d in await db.Set<Driver>().AsNoTracking().Where(d => d.Status != DriverStatus.Inactive).ToListAsync(ct)) { Add(d.FullName, "Bằng lái", d.LicenseExpiry); Add(d.FullName, "Khám sức khoẻ", d.HealthCheckExpiry); }
        var ms = await db.Set<Maintenance>().AsNoTracking().Where(m => m.NextDate != null && m.Vehicle!.Status != VehicleStatus.Inactive).GroupBy(m => m.VehicleId).Select(g => new { g.Key, Next = g.Max(m => m.NextDate) }).ToListAsync(ct);
        var plates = await db.Set<Vehicle>().ToDictionaryAsync(v => v.Id, v => v.Plate, ct);
        foreach (var m in ms) Add($"Xe {plates[m.Key]}", "Bảo dưỡng", m.Next);
        return list.OrderBy(x => x.Date).ToList();
    }
}

/// <summary>Nhắc giấy tờ sắp hết hạn: mỗi giấy tờ nhắc ở mốc 30, 15, 7 ngày và mỗi ngày khi đã quá hạn.</summary>
internal sealed class FleetExpiryJob(IAppDbFactory dbf, IClock clock, INotificationService notify, IDirectory directory) : IScheduledJob
{
    public string Name => "Nhắc giấy tờ xe, tài xế";
    public TimeSpan Interval => TimeSpan.FromHours(6);
    public async Task RunAsync(CancellationToken ct)
    {
        await using var db = dbf.Create();
        var items = await FleetService.ExpiriesAsync(db, clock.Today, 30, ct);
        if (items.Count == 0) return;
        var staff = await directory.StaffWithPermissionAsync(Permissions.FleetManage, ct);
        foreach (var i in items)
        {
            var stage = i.DaysLeft < 0 ? $"over{clock.Today:yyyyMMdd}" : i.DaysLeft <= 7 ? "7" : i.DaysLeft <= 15 ? "15" : "30";
            await notify.NotifyAsync(staff, $"{i.Subject}: {i.What.ToLowerInvariant()} {(i.DaysLeft < 0 ? "đã hết hạn" : $"còn {i.DaysLeft} ngày")}", $"Ngày {i.Date:dd/MM/yyyy}.", "/fleet", "fleet", $"exp-{i.Subject}-{i.What}-{i.Date:yyyyMMdd}-{stage}", ct: ct);
        }
    }
}

/// <summary>Ảnh, chữ ký giao hàng: nhân viên điều phối / xem đơn, tài xế của chuyến, khách của đơn (chỉ xem).</summary>
internal sealed class StopAttachmentPolicy(IAppDbFactory dbf) : IAttachmentAccessPolicy
{
    public string OwnerType => EntityTypes.TripStop;
    public async Task<bool> CanViewAsync(Guid ownerId, ICurrentUser user, CancellationToken ct)
    {
        if (user.HasPermission(Permissions.DispatchView) || user.HasPermission(Permissions.OrderView)) return true;
        await using var db = dbf.Create();
        if (user.IsCustomer) return await db.Set<TripStop>().AnyAsync(s => s.Id == ownerId && s.Order!.CustomerId == user.PartnerId, ct);
        return user.IsDriver && await db.Set<TripStop>().AnyAsync(s => s.Id == ownerId && db.Set<Trip>().Any(t => t.Id == s.TripId && t.DriverId == user.DriverId), ct);
    }
    public async Task<bool> CanEditAsync(Guid ownerId, ICurrentUser user, CancellationToken ct) => user.HasPermission(Permissions.DispatchManage) || (user.IsDriver && await CanViewAsync(ownerId, user, ct));
}

internal sealed class ExpenseAttachmentPolicy(IAppDbFactory dbf) : IAttachmentAccessPolicy
{
    public string OwnerType => EntityTypes.Expense;
    public async Task<bool> CanViewAsync(Guid ownerId, ICurrentUser user, CancellationToken ct)
    {
        if (user.HasPermission(Permissions.DispatchView)) return true;
        if (!user.IsDriver) return false;
        await using var db = dbf.Create();
        return await db.Set<DriverExpense>().AnyAsync(e => e.Id == ownerId && e.DriverId == user.DriverId, ct);
    }
    public Task<bool> CanEditAsync(Guid ownerId, ICurrentUser user, CancellationToken ct) => user.HasPermission(Permissions.DispatchManage) ? Task.FromResult(true) : CanViewAsync(ownerId, user, ct);
}

internal sealed class FleetDashboard(IAppDbFactory dbf, IClock clock, ICurrentUser me, TripService trips) : IDashboardContributor
{
    public async Task<IEnumerable<DashboardItem>> GetAsync(CancellationToken ct)
    {
        if (!me.HasPermission(Permissions.DispatchView) && !me.HasPermission(Permissions.FleetManage)) return [];
        await using var db = dbf.Create();
        var list = new List<DashboardItem>();
        if (me.HasPermission(Permissions.DispatchView))
        {
            var wait = (await trips.CandidatesAsync(ct)).Count;
            var run = await db.Set<Trip>().CountAsync(t => t.Status == TripStatus.InProgress, ct);
            var exp = await db.Set<DriverExpense>().CountAsync(e => e.Status == ExpenseStatus.Pending, ct);
            list.Add(new("fleet", "Đơn chờ xếp chuyến", wait, "/dispatch", wait > 0 ? "warning" : "info"));
            list.Add(new("fleet", "Chuyến đang chạy", run, "/trips?status=InProgress"));
            list.Add(new("fleet", "Chi phí tài xế chờ duyệt", exp, "/expenses", exp > 0 ? "warning" : "info"));
        }
        var e30 = await FleetService.ExpiriesAsync(db, clock.Today, 30, ct);
        list.Add(new("fleet", "Giấy tờ hết hạn trong 30 ngày", e30.Count, "/fleet", e30.Any(x => x.DaysLeft < 0) ? "error" : e30.Count > 0 ? "warning" : "info"));
        return list;
    }
}

public static class FleetModule
{
    public static IServiceCollection AddFleetModule(this IServiceCollection s)
    {
        s.AddScoped<TripService>(); s.AddScoped<FleetService>(); s.AddScoped<IScheduledJob, FleetExpiryJob>();
        s.AddScoped<IAttachmentAccessPolicy, StopAttachmentPolicy>(); s.AddScoped<IAttachmentAccessPolicy, ExpenseAttachmentPolicy>(); s.AddScoped<IDashboardContributor, FleetDashboard>();
        return s;
    }
}
