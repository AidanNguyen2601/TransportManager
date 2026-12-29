using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Fleet;

/// <summary>Chặng xe của một đơn. Full: lấy → giao tận nơi. FirstMile: lấy → cảng / sân bay đi. LastMile: cảng / sân bay đến → giao.</summary>
public enum TripLeg { Full = 0, FirstMile = 1, LastMile = 2 }

public sealed record TripOrderInput(Guid OrderId, TripLeg Leg);
public sealed class TripEdit
{
    public Guid? Id { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? DriverId { get; set; }
    public Guid? CarrierId { get; set; }
    public string? ExternalPlate { get; set; }
    public string? ExternalDriver { get; set; }
    public string? ExternalPhone { get; set; }
    public decimal HireCost { get; set; }
    public DateTime PlannedStart { get; set; }             // UTC
    public DateTime PlannedEnd { get; set; }               // UTC
    public string? Note { get; set; }
    public List<TripOrderInput> Orders { get; set; } = [];
}

public sealed record PlanCandidate(Guid OrderId, string Code, string CustomerName, TransportMode Mode, TradeDirection Direction, OrderStatus Status, string Pickup, string? Port, string? DestPort, string Delivery, decimal GrossKg, decimal Cbm, int Containers,
    DateTime? PickupAt, DateTime? DeliveryDue, TripLeg SuggestedLeg);
public sealed record TripListItem(Guid Id, string Code, string? Plate, string? DriverName, string? CarrierName, DateTime PlannedStart, DateTime PlannedEnd, TripStatus Status, int Stops, int DoneStops, decimal GrossKg, decimal? PayloadKg, string OrderCodes);
public sealed record StopView(Guid Id, int Seq, Guid OrderId, string OrderCode, string CustomerName, StopKind Kind, bool IsFinal, string Place, string? Contact, string? Phone, StopStatus Status, DateTime? ArrivedAt, DateTime? DoneAt,
    string? ReceiverName, string? FailReason, string? Note, string Cargo, int Packages, decimal GrossKg, double? Lat, double? Lng);
public sealed record ExpenseView(Guid Id, Guid TripId, string TripCode, string? DriverName, string? TypeName, decimal Amount, DateTime At, string? Note, ExpenseStatus Status, string? RejectReason);
public sealed record TripDetail(Trip Trip, string? Plate, string? VehicleType, decimal? PayloadKg, string? DriverName, string? DriverPhone, string? CarrierName, List<StopView> Stops, List<ExpenseView> Expenses, decimal GrossKg, decimal Cbm, List<string> Warnings);
public sealed record OrderStopView(Guid StopId, Guid TripId, string TripCode, string? Plate, string? DriverName, string? DriverPhone, StopKind Kind, bool IsFinal, string Place, StopStatus Status, DateTime? ArrivedAt, DateTime? DoneAt, string? ReceiverName, string? FailReason, double? TripLat, double? TripLng, DateTime? PositionAt);
public sealed record StopAction(double? Lat, double? Lng, string? ReceiverName, string? Reason, string? Note);

public sealed class TripService(IAppDbFactory dbf, ICurrentUser me, IClock clock, INotificationService notify, IDirectory directory)
{
    public static string StatusName(TripStatus s) => s switch { TripStatus.Planned => "Chưa giao xe", TripStatus.Assigned => "Đã giao xe", TripStatus.InProgress => "Đang chạy", TripStatus.Completed => "Hoàn thành", _ => "Đã huỷ" };
    public static string StopName(StopStatus s) => s switch { StopStatus.Pending => "Chưa đến", StopStatus.Arrived => "Đã đến", StopStatus.Done => "Xong", _ => "Không thành công" };
    public static string LegName(TripLeg l) => l switch { TripLeg.Full => "Lấy → giao tận nơi", TripLeg.FirstMile => "Lấy → cảng / sân bay đi", _ => "Cảng / sân bay đến → giao" };
    public static string ExpenseName(ExpenseStatus s) => s switch { ExpenseStatus.Pending => "Chờ duyệt", ExpenseStatus.Approved => "Đã duyệt", _ => "Từ chối" };

    /// <summary>Đơn cần xếp xe: trong nước / bộ biên giới đã xác nhận; quốc tế cần chặng đầu (chưa có chuyến kéo ra cảng) hoặc chặng cuối (hàng đã đến).</summary>
    public async Task<List<PlanCandidate>> CandidatesAsync(CancellationToken ct = default)
    {
        me.Require(Permissions.DispatchView);
        await using var db = dbf.Create();
        var live = db.Set<TripStop>().Join(db.Set<Trip>().Where(t => t.Status != TripStatus.Cancelled), s => s.TripId, t => t.Id, (s, t) => s);
        var rows = await db.Set<TransportOrder>().AsNoTracking()
            .Where(o => o.Status == OrderStatus.Confirmed || ((o.Status == OrderStatus.Planned || o.Status == OrderStatus.InTransit) && o.Mode >= TransportMode.SeaFcl))
            .OrderBy(o => o.PickupAt ?? o.CreatedAt).Take(300)
            .Select(o => new
            {
                o.Id, o.Code, Customer = o.Customer!.Name, o.Mode, o.Direction, o.Status, o.PickupAddress, Port = o.Origin!.Name, DestPort = o.Destination!.Name, o.DeliveryAddress, o.GrossKg, o.Cbm, o.Containers, o.PickupAt, o.DeliveryDue,
                HasFirst = live.Any(s => s.OrderId == o.Id && !s.IsFinal && s.Kind == StopKind.Delivery && s.Status != StopStatus.Failed) || db.Set<OrderMilestone>().Any(m => m.OrderId == o.Id && (m.Code == MilestoneCode.Departed || m.Code == MilestoneCode.AtWarehouse)),
                HasFinal = live.Any(s => s.OrderId == o.Id && s.IsFinal && s.Kind == StopKind.Delivery && s.Status != StopStatus.Failed),
                Arrived = db.Set<OrderMilestone>().Any(m => m.OrderId == o.Id && m.Code == MilestoneCode.Arrived)
            }).ToListAsync(ct);
        var result = new List<PlanCandidate>();
        foreach (var o in rows)
        {
            TripLeg? leg = o.Mode is TransportMode.Ftl or TransportMode.Ltl or TransportMode.CrossBorder ? (o.HasFinal ? null : TripLeg.Full)
                : o.Direction == TradeDirection.Export ? (o.HasFirst ? null : TripLeg.FirstMile)
                : o.HasFinal || !o.Arrived ? null : TripLeg.LastMile;
            if (leg is { } l) result.Add(new PlanCandidate(o.Id, o.Code, o.Customer, o.Mode, o.Direction, o.Status, o.PickupAddress, o.Port, o.DestPort, o.DeliveryAddress, o.GrossKg, o.Cbm, o.Containers, o.PickupAt, o.DeliveryDue, l));
        }
        return result;
    }

    public async Task<PagedResult<TripListItem>> ListAsync(DateOnly? date, TripStatus? status, bool openOnly, string? search, int page, int pageSize = 30, CancellationToken ct = default)
    {
        me.Require(Permissions.DispatchView);
        await using var db = dbf.Create();
        var q = db.Set<Trip>().AsNoTracking();
        if (date is { } d) { var a = VnTime.ToUtc(d, TimeOnly.MinValue); var b = a.AddDays(1); q = q.Where(t => t.PlannedStart < b && t.PlannedEnd > a); }
        if (status is { } s) q = q.Where(t => t.Status == s);
        if (openOnly) q = q.Where(t => t.Status <= TripStatus.InProgress);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var p = $"%{TextUtil.Normalize(search)}%";
            q = q.Where(t => EF.Functions.ILike(t.Code, p) || (t.Vehicle != null && EF.Functions.ILike(t.Vehicle.Plate, p)) || (t.ExternalPlate != null && EF.Functions.ILike(t.ExternalPlate, p))
                             || (t.Driver != null && EF.Functions.ILike(EF.Functions.Unaccent(t.Driver.FullName), p)) || t.Stops.Any(x => EF.Functions.ILike(x.Order!.Code, p)));
        }
        return await Rows(db, q, page, pageSize, ct);
    }

    private static async Task<PagedResult<TripListItem>> Rows(IAppDb db, IQueryable<Trip> q, int page, int pageSize, CancellationToken ct)
    {
        var r = await q.OrderBy(t => t.Status == TripStatus.Completed || t.Status == TripStatus.Cancelled).ThenByDescending(t => t.PlannedStart).Select(t => new
        {
            t.Id, t.Code, Plate = t.Vehicle!.Plate, t.ExternalPlate, Driver = t.Driver!.FullName, t.ExternalDriver, Carrier = t.Carrier!.Name, t.PlannedStart, t.PlannedEnd, t.Status, Payload = (decimal?)t.Vehicle.PayloadKg,
            Total = t.Stops.Count, Done = t.Stops.Count(s => s.Status == StopStatus.Done || s.Status == StopStatus.Failed),
            Orders = t.Stops.Where(s => s.Kind == StopKind.Pickup).Select(s => new { s.Order!.Code, s.Order.GrossKg }).ToList()
        }).ToPagedAsync(page, pageSize, ct);
        return new PagedResult<TripListItem>(r.Items.Select(t => new TripListItem(t.Id, t.Code, t.Plate ?? t.ExternalPlate, t.Driver ?? t.ExternalDriver, t.Carrier, t.PlannedStart, t.PlannedEnd, t.Status, t.Total, t.Done,
            t.Orders.Sum(o => o.GrossKg), t.Payload, string.Join(", ", t.Orders.Select(o => o.Code).Distinct()))).ToList(), r.Total, r.Page, r.PageSize);
    }

    /// <summary>Lập hoặc sửa chuyến. Danh sách đơn chỉ đổi được khi chuyến chưa chạy.</summary>
    public async Task<Guid> SaveAsync(TripEdit m, CancellationToken ct = default)
    {
        me.Require(Permissions.DispatchManage);
        new Guard().Require(m.PlannedEnd > m.PlannedStart, "PlannedEnd", "Giờ kết thúc phải sau giờ bắt đầu.").Require(m.PlannedEnd - m.PlannedStart <= TimeSpan.FromDays(30), "PlannedEnd", "Một chuyến tối đa 30 ngày.")
            .Require(m.Orders.Count > 0, "Orders", "Chọn ít nhất một đơn hàng.").Require(m.Orders.Select(o => o.OrderId).Distinct().Count() == m.Orders.Count, "Orders", "Một đơn chỉ có một chặng trong chuyến.")
            .Require(m.CarrierId is null || (m.VehicleId is null && m.DriverId is null), "CarrierId", "Chọn xe nhà hoặc nhà xe thuê ngoài, không chọn cả hai.")
            .Require(m.DriverId is null || m.VehicleId is not null, "VehicleId", "Chọn xe cho tài xế.").Require(m.HireCost >= 0, "HireCost", "Cước thuê không được âm.").ThrowIfInvalid();
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var t = m.Id is { } id ? await db.Set<Trip>().Include(x => x.Stops).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("chuyến") : null;
        if (t is not null && t.Status > TripStatus.Assigned) throw new AppException("Chuyến đang chạy hoặc đã kết thúc, không sửa được.");
        var isNew = t is null;
        if (t is null) { t = new Trip { Code = await Numbering.NextAsync(db, "CX", clock.Today, ct) }; db.Set<Trip>().Add(t); }

        var ids = m.Orders.Select(o => o.OrderId).ToList();
        var orders = await db.Set<TransportOrder>().Include(o => o.Origin).Include(o => o.Destination).Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, ct);
        if (orders.Count != ids.Count) throw new ValidationException("Có đơn hàng không tồn tại.");
        var previous = t.Stops.Select(s => s.OrderId).ToHashSet();
        foreach (var o in orders.Values.Where(o => !previous.Contains(o.Id)))
            if (!o.IsOpen) throw new ValidationException($"Đơn {o.Code} đang ở trạng thái {SalesText.Status(o.Status).ToLowerInvariant()}, không xếp chuyến được.");
        // một chặng của đơn chỉ thuộc một chuyến còn hiệu lực
        foreach (var i in m.Orders)
        {
            var final = i.Leg != TripLeg.FirstMile;
            if (await db.Set<TripStop>().AnyAsync(s => s.OrderId == i.OrderId && s.TripId != t.Id && s.Kind == StopKind.Delivery && s.IsFinal == final && s.Status != StopStatus.Failed && db.Set<Trip>().Any(x => x.Id == s.TripId && x.Status != TripStatus.Cancelled), ct))
                throw new ValidationException($"Đơn {orders[i.OrderId].Code} đã nằm trong chuyến khác.");
        }

        if (m.VehicleId is { } vid)
        {
            var v = await db.Set<Vehicle>().FirstOrDefaultAsync(x => x.Id == vid, ct) ?? throw new ValidationException("Xe không hợp lệ.");
            var end = VnTime.DateOf(m.PlannedEnd);
            var kg = orders.Values.Sum(o => o.GrossKg);
            if (v.Status != VehicleStatus.Active) throw new ValidationException($"Xe {v.Plate} đang bảo dưỡng hoặc ngừng dùng.");
            if (v.InspectionExpiry < end) throw new ValidationException($"Xe {v.Plate} hết hạn đăng kiểm {v.InspectionExpiry:dd/MM/yyyy}.");
            if (v.InsuranceExpiry < end) throw new ValidationException($"Xe {v.Plate} hết hạn bảo hiểm {v.InsuranceExpiry:dd/MM/yyyy}.");
            if (kg > v.PayloadKg) throw new ValidationException($"Quá tải: {kg:N0} kg, xe {v.Plate} chở tối đa {v.PayloadKg:N0} kg.");
        }
        if (m.DriverId is { } did)
        {
            var d = await db.Set<Driver>().FirstOrDefaultAsync(x => x.Id == did, ct) ?? throw new ValidationException("Tài xế không hợp lệ.");
            if (d.Status != DriverStatus.Active) throw new ValidationException($"Tài xế {d.FullName} đang nghỉ.");
            if (d.LicenseExpiry < VnTime.DateOf(m.PlannedEnd)) throw new ValidationException($"Bằng lái của {d.FullName} hết hạn {d.LicenseExpiry:dd/MM/yyyy}.");
        }
        if (m.CarrierId is { } cid && !await db.Set<Partner>().AnyAsync(p => p.Id == cid && p.Carrier != CarrierKind.None, ct)) throw new ValidationException("Nhà xe không hợp lệ.");

        var oldDriver = t.DriverId;
        t.VehicleId = m.VehicleId; t.DriverId = m.DriverId; t.CarrierId = m.CarrierId; t.HireCost = m.CarrierId is null ? 0 : m.HireCost;
        t.ExternalPlate = m.CarrierId is null ? null : TextUtil.Trim(m.ExternalPlate)?.ToUpperInvariant(); t.ExternalDriver = m.CarrierId is null ? null : TextUtil.Trim(m.ExternalDriver); t.ExternalPhone = m.CarrierId is null ? null : TextUtil.Trim(m.ExternalPhone);
        t.PlannedStart = m.PlannedStart; t.PlannedEnd = m.PlannedEnd; t.Note = TextUtil.Trim(m.Note);
        t.Status = (t.VehicleId is not null && t.DriverId is not null) || t.CarrierId is not null ? TripStatus.Assigned : TripStatus.Planned;

        t.Stops.Clear();
        var seq = 1;
        foreach (var i in m.Orders)
        {
            var o = orders[i.OrderId];
            var (place, contact, phone) = i.Leg == TripLeg.LastMile ? (PlaceOf(o.Destination) ?? o.DeliveryAddress, o.Destination?.ContactName, o.Destination?.Phone) : (o.PickupAddress, o.PickupContact, o.PickupPhone);
            t.Stops.Add(new TripStop { TripId = t.Id, Seq = seq++, OrderId = o.Id, Kind = StopKind.Pickup, IsFinal = i.Leg != TripLeg.FirstMile, Place = place, Contact = contact, Phone = phone });
        }
        foreach (var i in m.Orders)
        {
            var o = orders[i.OrderId];
            var (place, contact, phone) = i.Leg == TripLeg.FirstMile ? (PlaceOf(o.Origin) ?? o.PickupAddress, o.Origin?.ContactName, o.Origin?.Phone) : (o.DeliveryAddress, o.ConsigneeName, o.ConsigneePhone);
            t.Stops.Add(new TripStop { TripId = t.Id, Seq = seq++, OrderId = o.Id, Kind = StopKind.Delivery, IsFinal = i.Leg != TripLeg.FirstMile, Place = place, Contact = contact, Phone = phone });
        }

        foreach (var o in orders.Values)
        {
            OrderFlow.Advance(o, OrderStatus.Planned);
            if (t.Status == TripStatus.Assigned && !previous.Contains(o.Id)) OrderFlow.Add(db, o.Id, MilestoneCode.VehicleAssigned, clock.UtcNow, note: $"Chuyến {t.Code}", isPublic: false);
        }
        foreach (var removed in previous.Except(ids)) await ReleaseOrderAsync(db, removed, t.Id, ct);
        await SyncHireCostAsync(db, t, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23P01" } pg)
        { throw new ValidationException(pg.ConstraintName == "ex_trips_driver" ? "Tài xế đã có chuyến khác trùng khung giờ này." : "Xe đã có chuyến khác trùng khung giờ này."); }
        await tx.CommitAsync(ct);
        if (t.DriverId is { } dr && (isNew || dr != oldDriver))
            await notify.NotifyAsync(await directory.DriverUsersAsync(dr, ct), $"Chuyến mới {t.Code}", $"Khởi hành {VnTime.ToLocal(t.PlannedStart):HH:mm dd/MM}, {t.Stops.Count} điểm dừng.", $"app://trip/{t.Id}", "fleet", ct: ct);
        return t.Id;
    }

    private static string? PlaceOf(Location? l) => l is null ? null : string.IsNullOrEmpty(l.Address) ? l.Name : $"{l.Name} — {l.Address}";

    /// <summary>Đơn bị gỡ khỏi chuyến: trả về chờ xếp nếu không còn chuyến / lô nào khác.</summary>
    private static async Task ReleaseOrderAsync(IAppDb db, Guid orderId, Guid tripId, CancellationToken ct)
    {
        var o = await db.Set<TransportOrder>().FirstAsync(x => x.Id == orderId, ct);
        if (o.Status != OrderStatus.Planned || SalesText.IsInternational(o.Mode) && o.Mode != TransportMode.CrossBorder) return;
        if (!await db.Set<TripStop>().AnyAsync(s => s.OrderId == orderId && s.TripId != tripId && db.Set<Trip>().Any(x => x.Id == s.TripId && x.Status != TripStatus.Cancelled), ct)) o.Status = OrderStatus.Confirmed;
    }

    private async Task SyncHireCostAsync(IAppDb db, Trip t, CancellationToken ct)
    {
        var c = await db.Set<Charge>().FirstOrDefaultAsync(x => x.TripId == t.Id && x.Side == ChargeSide.Cost, ct);
        if (c?.StatementId is not null) { if (t.CarrierId != c.PartnerId || t.HireCost != c.UnitPrice) throw new AppException("Cước thuê xe đã lên bảng kê phải trả, không đổi được."); return; }
        if (t.CarrierId is null || t.HireCost <= 0) { if (c is not null) db.Set<Charge>().Remove(c); return; }
        if (c is null) { c = new Charge { Side = ChargeSide.Cost, TripId = t.Id, Date = VnTime.DateOf(t.PlannedStart), VatRate = 8 }; db.Set<Charge>().Add(c); }
        c.PartnerId = t.CarrierId.Value; c.Description = $"Cước thuê xe chuyến {t.Code}"; c.UnitPrice = t.HireCost;
        c.Recalculate();
    }

    private IQueryable<Trip> Accessible(IAppDb db)
    {
        if (me.IsDriver) { var d = me.RequireDriver(); return db.Set<Trip>().Where(t => t.DriverId == d); }
        me.Require(Permissions.DispatchView);
        return db.Set<Trip>();
    }

    public async Task<TripDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var t = await Accessible(db).AsNoTracking().Include(x => x.Vehicle).Include(x => x.Driver).Include(x => x.Carrier).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("chuyến");
        var stops = await db.Set<TripStop>().AsNoTracking().Where(s => s.TripId == id).OrderBy(s => s.Seq)
            .Select(s => new { S = s, s.Order!.Code, Customer = s.Order.Customer!.Name, s.Order.CargoDescription, s.Order.Packages, s.Order.GrossKg, s.Order.Cbm }).ToListAsync(ct);
        var views = stops.Select(x => new StopView(x.S.Id, x.S.Seq, x.S.OrderId, x.Code, x.Customer, x.S.Kind, x.S.IsFinal, x.S.Place, x.S.Contact, x.S.Phone, x.S.Status, x.S.ArrivedAt, x.S.DoneAt, x.S.ReceiverName, x.S.FailReason, x.S.Note,
            x.CargoDescription, x.Packages, x.GrossKg, x.S.Lat, x.S.Lng)).ToList();
        var kg = stops.Where(x => x.S.Kind == StopKind.Pickup).Sum(x => x.GrossKg); var cbm = stops.Where(x => x.S.Kind == StopKind.Pickup).Sum(x => x.Cbm);
        var warn = new List<string>();
        if (t.Vehicle is { } v)
        {
            if (v.VolumeCbm > 0 && cbm > v.VolumeCbm) warn.Add($"Thể tích hàng {cbm:0.#} m³ vượt thùng xe {v.VolumeCbm:0.#} m³.");
            if (v.BadgeExpiry < clock.Today) warn.Add($"Phù hiệu xe hết hạn {v.BadgeExpiry:dd/MM/yyyy}.");
        }
        if (t.Status <= TripStatus.Assigned && t.PlannedStart < clock.UtcNow) warn.Add("Đã quá giờ khởi hành dự kiến.");
        var exp = await ExpenseRows(db, db.Set<DriverExpense>().Where(e => e.TripId == id)).ToListAsync(ct);
        return new TripDetail(t, t.Vehicle?.Plate ?? t.ExternalPlate, t.Vehicle?.Type, t.Vehicle?.PayloadKg, t.Driver?.FullName ?? t.ExternalDriver, t.Driver?.Phone ?? t.ExternalPhone, t.Carrier?.Name, views, exp, kg, cbm, warn);
    }

    public async Task<TripEdit> GetForEditAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.DispatchManage);
        await using var db = dbf.Create();
        var t = await db.Set<Trip>().AsNoTracking().Include(x => x.Stops).ThenInclude(s => s.Order).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("chuyến");
        return new TripEdit
        {
            Id = t.Id, VehicleId = t.VehicleId, DriverId = t.DriverId, CarrierId = t.CarrierId, ExternalPlate = t.ExternalPlate, ExternalDriver = t.ExternalDriver, ExternalPhone = t.ExternalPhone, HireCost = t.HireCost, PlannedStart = t.PlannedStart, PlannedEnd = t.PlannedEnd, Note = t.Note,
            Orders = t.Stops.Where(s => s.Kind == StopKind.Pickup).OrderBy(s => s.Seq).Select(s => new TripOrderInput(s.OrderId, !s.IsFinal ? TripLeg.FirstMile
                : s.Order!.Mode is TransportMode.Ftl or TransportMode.Ltl or TransportMode.CrossBorder ? TripLeg.Full : TripLeg.LastMile)).ToList()
        };
    }

    // ---------------- Chạy chuyến (tài xế hoặc điều phối) ----------------
    private async Task<Trip> ForRunAsync(IAppDb db, Guid id, CancellationToken ct)
    {
        if (!me.IsDriver) me.Require(Permissions.DispatchManage);
        return await Accessible(db).Include(x => x.Stops).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("chuyến");
    }

    private void Position(Trip t, double? lat, double? lng)
    {
        if (lat is >= -90 and <= 90 && lng is >= -180 and <= 180) { t.LastLat = lat; t.LastLng = lng; t.LastPositionAt = clock.UtcNow; }
    }

    public async Task StartAsync(Guid id, int? odometer, double? lat = null, double? lng = null, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var t = await ForRunAsync(db, id, ct);
        if (t.Status != TripStatus.Assigned) throw new AppException(t.Status == TripStatus.Planned ? "Chuyến chưa được giao xe và tài xế." : "Chuyến đã chạy hoặc đã kết thúc.");
        if (t.VehicleId is { } vid && odometer is { } km)
        {
            var v = await db.Set<Vehicle>().FirstAsync(x => x.Id == vid, ct);
            if (km < v.OdometerKm) throw new ValidationException($"Số km phải từ {v.OdometerKm:N0} trở lên.");
            v.OdometerKm = km;
        }
        t.Status = TripStatus.InProgress; t.StartedAt = clock.UtcNow; t.StartOdometer = odometer;
        Position(t, lat, lng);
        await db.SaveChangesAsync(ct);
    }

    public async Task PositionAsync(Guid id, double lat, double lng, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var t = await ForRunAsync(db, id, ct);
        if (t.Status != TripStatus.InProgress) return;
        Position(t, lat, lng);
        await db.SaveChangesAsync(ct);
    }

    public async Task ArriveAsync(Guid stopId, StopAction a, CancellationToken ct = default) => await ActAsync(stopId, StopStatus.Arrived, a, ct);
    public async Task CompleteStopAsync(Guid stopId, StopAction a, CancellationToken ct = default) => await ActAsync(stopId, StopStatus.Done, a, ct);
    public async Task FailStopAsync(Guid stopId, StopAction a, CancellationToken ct = default) => await ActAsync(stopId, StopStatus.Failed, a, ct);

    private async Task ActAsync(Guid stopId, StopStatus to, StopAction a, CancellationToken ct)
    {
        await using var db = dbf.Create();
        var tripId = await db.Set<TripStop>().Where(s => s.Id == stopId).Select(s => (Guid?)s.TripId).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("điểm dừng");
        var t = await ForRunAsync(db, tripId, ct);
        if (t.Status != TripStatus.InProgress) throw new AppException("Bấm bắt đầu chuyến trước khi cập nhật điểm dừng.");
        var s = t.Stops.First(x => x.Id == stopId);
        if (s.Status is StopStatus.Done or StopStatus.Failed) throw new AppException("Điểm dừng đã được cập nhật.");
        if (to == StopStatus.Arrived && s.Status == StopStatus.Arrived) return;
        if (s.Kind == StopKind.Delivery && to == StopStatus.Done)
        {
            if (t.Stops.First(x => x.OrderId == s.OrderId && x.Kind == StopKind.Pickup).Status != StopStatus.Done) throw new AppException("Chưa lấy hàng của đơn này.");
            if (string.IsNullOrWhiteSpace(a.ReceiverName)) throw new ValidationException("Nhập tên người nhận.");
            if (me.IsDriver && !await db.Set<Attachment>().AnyAsync(x => x.OwnerType == EntityTypes.TripStop && x.OwnerId == s.Id, ct)) throw new ValidationException("Chụp ảnh giao hàng hoặc lấy chữ ký trước khi hoàn thành.");
        }
        if (to == StopStatus.Failed && string.IsNullOrWhiteSpace(a.Reason)) throw new ValidationException("Nhập lý do không thành công.");

        var now = clock.UtcNow;
        Position(t, a.Lat, a.Lng);
        s.Lat = a.Lat ?? s.Lat; s.Lng = a.Lng ?? s.Lng; s.Note = TextUtil.Trim(a.Note) ?? s.Note;
        s.ArrivedAt ??= now;
        s.Status = to;
        var o = await db.Set<TransportOrder>().Include(x => x.Destination).FirstAsync(x => x.Id == s.OrderId, ct);
        MilestoneCode? code = null; string? note = null;
        switch (to)
        {
            case StopStatus.Arrived when s is { Kind: StopKind.Delivery, IsFinal: true }: code = MilestoneCode.OutForDelivery; note = "Xe đã đến điểm giao"; break;
            case StopStatus.Done:
                s.DoneAt = now; s.ReceiverName = TextUtil.Trim(a.ReceiverName);
                if (s.Kind == StopKind.Pickup)
                {
                    code = s.IsFinal && SalesText.IsInternational(o.Mode) && o.Mode != TransportMode.CrossBorder ? MilestoneCode.OutForDelivery : MilestoneCode.PickedUp;
                    OrderFlow.Advance(o, OrderStatus.InTransit);
                }
                else if (s.IsFinal) { code = MilestoneCode.Delivered; note = $"Người nhận: {s.ReceiverName}"; OrderFlow.Advance(o, OrderStatus.Delivered); o.DeliveredAt = now; }
                else code = MilestoneCode.AtWarehouse;
                break;
            case StopStatus.Failed:
                s.DoneAt = now; s.FailReason = a.Reason!.Trim(); code = MilestoneCode.Exception; note = s.FailReason;
                // không lấy được hàng thì không thể giao: bỏ luôn điểm giao của đơn
                if (s.Kind == StopKind.Pickup)
                    foreach (var d in t.Stops.Where(x => x.OrderId == s.OrderId && x.Id != s.Id)) { d.Status = StopStatus.Failed; d.DoneAt = now; d.FailReason = "Không lấy được hàng"; }
                // trả đơn về danh sách chờ xếp chuyến lại
                if (!SalesText.IsInternational(o.Mode) || o.Mode == TransportMode.CrossBorder) o.Status = OrderStatus.Confirmed;
                break;
        }
        if (code is { } c) OrderFlow.Add(db, o.Id, c, now, s.Place, note);
        if (t.Stops.All(x => x.Status is StopStatus.Done or StopStatus.Failed)) { t.Status = TripStatus.Completed; t.CompletedAt = now; }
        await db.SaveChangesAsync(ct);

        if (code is { } cc && cc is MilestoneCode.PickedUp or MilestoneCode.OutForDelivery or MilestoneCode.Delivered)
            await notify.NotifyAsync(await directory.CustomerUsersAsync(o.CustomerId, ct), $"{o.Code}: {SalesText.Milestone(code!.Value)}", note ?? s.Place, $"app://order/{o.Id}", "sales", ct: ct);
        if (to == StopStatus.Failed)
            await notify.NotifyAsync(await directory.StaffWithPermissionAsync(Permissions.DispatchManage, ct), $"{t.Code}: {(s.Kind == StopKind.Pickup ? "không lấy được hàng" : "giao không thành công")} {o.Code}", s.FailReason!, $"/trips/{t.Id}", "fleet", ct: ct);
        if (t.Status == TripStatus.Completed)
            await notify.NotifyAsync(await directory.StaffWithPermissionAsync(Permissions.DispatchManage, ct), $"Chuyến {t.Code} đã hoàn thành", $"{t.Stops.Count(x => x.Status == StopStatus.Done)}/{t.Stops.Count} điểm thành công.", $"/trips/{t.Id}", "fleet", ct: ct);
    }

    public async Task SetEndOdometerAsync(Guid id, int km, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var t = await ForRunAsync(db, id, ct);
        if (t.Status is not (TripStatus.InProgress or TripStatus.Completed)) throw new AppException("Chuyến chưa chạy.");
        if (km < (t.StartOdometer ?? 0)) throw new ValidationException("Số km kết thúc phải lớn hơn số km bắt đầu.");
        t.EndOdometer = km;
        if (t.VehicleId is { } vid) await db.Set<Vehicle>().Where(v => v.Id == vid && v.OdometerKm < km).ExecuteUpdateAsync(x => x.SetProperty(v => v.OdometerKm, km), ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task CancelAsync(Guid id, string reason, CancellationToken ct = default)
    {
        me.Require(Permissions.DispatchManage);
        if (string.IsNullOrWhiteSpace(reason)) throw new ValidationException("Nhập lý do huỷ.");
        await using var db = dbf.Create();
        var t = await db.Set<Trip>().Include(x => x.Stops).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("chuyến");
        if (t.Status >= TripStatus.InProgress) throw new AppException("Chuyến đang chạy hoặc đã kết thúc, không huỷ được.");
        t.HireCost = 0; await SyncHireCostAsync(db, t, ct);
        t.Status = TripStatus.Cancelled; t.CancelReason = reason.Trim();
        foreach (var o in t.Stops.Select(s => s.OrderId).Distinct().ToList()) await ReleaseOrderAsync(db, o, t.Id, ct);
        await db.SaveChangesAsync(ct);
        if (t.DriverId is { } d) await notify.NotifyAsync(await directory.DriverUsersAsync(d, ct), $"Chuyến {t.Code} đã huỷ", t.CancelReason, null, "fleet", ct: ct);
    }

    public async Task<PagedResult<TripListItem>> MyTripsAsync(bool openOnly, int page, CancellationToken ct = default)
    {
        var d = me.RequireDriver();
        await using var db = dbf.Create();
        var q = db.Set<Trip>().AsNoTracking().Where(t => t.DriverId == d && t.Status != TripStatus.Cancelled);
        q = openOnly ? q.Where(t => t.Status <= TripStatus.InProgress) : q.Where(t => t.Status == TripStatus.Completed);
        return await Rows(db, q, page, 30, ct);
    }

    /// <summary>Các chặng xe của một đơn (nhân viên xem đơn hoặc khách của đơn). Vị trí xe chỉ trả về khi chuyến đang chạy.</summary>
    public async Task<List<OrderStopView>> ForOrderAsync(Guid orderId, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        if (me.IsCustomer) { if (!await db.Set<TransportOrder>().AnyAsync(o => o.Id == orderId && o.CustomerId == me.PartnerId, ct)) throw new NotFoundException("đơn hàng"); }
        else me.RequireAny(Permissions.OrderView, Permissions.DispatchView);
        var rows = await db.Set<TripStop>().AsNoTracking().Where(s => s.OrderId == orderId).Join(db.Set<Trip>().Where(t => t.Status != TripStatus.Cancelled && t.Status != TripStatus.Planned), s => s.TripId, t => t.Id,
            (s, t) => new { S = s, T = t, Plate = t.Vehicle!.Plate, Driver = t.Driver!.FullName, t.Driver.Phone }).OrderBy(x => x.T.PlannedStart).ThenBy(x => x.S.Seq).ToListAsync(ct);
        return rows.Select(x =>
        {
            var live = x.T.Status == TripStatus.InProgress;
            return new OrderStopView(x.S.Id, x.T.Id, x.T.Code, x.Plate ?? x.T.ExternalPlate, x.Driver ?? x.T.ExternalDriver, live || !me.IsCustomer ? x.Phone ?? x.T.ExternalPhone : null, x.S.Kind, x.S.IsFinal, x.S.Place, x.S.Status, x.S.ArrivedAt, x.S.DoneAt, x.S.ReceiverName, x.S.FailReason,
                live ? x.T.LastLat : null, live ? x.T.LastLng : null, live ? x.T.LastPositionAt : null);
        }).ToList();
    }

    // ---------------- Chi phí tài xế ----------------
    private static IQueryable<ExpenseView> ExpenseRows(IAppDb db, IQueryable<DriverExpense> q) => q.AsNoTracking().OrderBy(e => e.Status != ExpenseStatus.Pending).ThenByDescending(e => e.At)
        .Select(e => new ExpenseView(e.Id, e.TripId, e.Trip!.Code, e.Trip.Driver!.FullName, db.Set<CatalogItem>().Where(c => c.Id == e.TypeId).Select(c => c.Name).FirstOrDefault(), e.Amount, e.At, e.Note, e.Status, e.RejectReason));

    public async Task<PagedResult<ExpenseView>> ExpensesAsync(ExpenseStatus? status, int page, int pageSize = 40, CancellationToken ct = default)
    {
        me.Require(Permissions.DispatchView);
        await using var db = dbf.Create();
        var q = db.Set<DriverExpense>().AsQueryable();
        if (status is { } s) q = q.Where(e => e.Status == s);
        return await ExpenseRows(db, q).ToPagedAsync(page, pageSize, ct);
    }

    public async Task<Guid> AddExpenseAsync(Guid tripId, Guid? typeId, decimal amount, string? note, CancellationToken ct = default)
    {
        if (amount is <= 0 or > 1_000_000_000) throw new ValidationException("Số tiền không hợp lệ.");
        await using var db = dbf.Create();
        var t = await ForRunAsync(db, tripId, ct);
        if (t.Status is TripStatus.Planned or TripStatus.Cancelled) throw new AppException("Chuyến chưa giao xe hoặc đã huỷ.");
        var e = new DriverExpense { TripId = tripId, DriverId = t.DriverId, TypeId = typeId, Amount = Money.Round(amount), At = clock.UtcNow, Note = TextUtil.Trim(note) };
        db.Set<DriverExpense>().Add(e);
        await db.SaveChangesAsync(ct);
        if (me.IsDriver) await notify.NotifyAsync(await directory.StaffWithPermissionAsync(Permissions.DispatchManage, ct), $"Chi phí chờ duyệt: {t.Code}", $"{me.FullName}: {e.Amount:N0} đ. {e.Note}", "/expenses", "fleet", ct: ct);
        return e.Id;
    }

    public async Task DecideExpenseAsync(Guid id, bool approve, string? reason, CancellationToken ct = default)
    {
        me.Require(Permissions.DispatchApprove);
        if (!approve && string.IsNullOrWhiteSpace(reason)) throw new ValidationException("Nhập lý do từ chối.");
        await using var db = dbf.Create();
        var e = await db.Set<DriverExpense>().Include(x => x.Trip).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("chi phí");
        if (e.Status != ExpenseStatus.Pending) throw new AppException("Khoản này đã được xử lý.");
        e.Status = approve ? ExpenseStatus.Approved : ExpenseStatus.Rejected; e.RejectReason = approve ? null : reason!.Trim(); e.DecidedBy = me.UserId;
        await db.SaveChangesAsync(ct);
        if (e.DriverId is { } d) await notify.NotifyAsync(await directory.DriverUsersAsync(d, ct), $"Chi phí {e.Amount:N0} đ {(approve ? "đã duyệt" : "bị từ chối")}", $"Chuyến {e.Trip!.Code}. {e.RejectReason}", $"app://trip/{e.TripId}", "fleet", ct: ct);
    }
}
