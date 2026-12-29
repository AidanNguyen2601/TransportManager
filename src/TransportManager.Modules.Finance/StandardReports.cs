using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Fleet;
using TransportManager.Modules.Forwarding;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using K = TransportManager.SharedKernel.ColumnKind;

namespace TransportManager.Modules.Finance;

/// <summary>
/// Danh mục báo cáo chuẩn. Doanh thu, chi phí chưa gồm VAT, tính theo đơn giao trong kỳ (cách tính như ChargeService.PnlAsync).
/// Báo cáo kinh doanh và công nợ phải thu lọc theo phạm vi dữ liệu của người xem.
/// </summary>
public sealed class StandardReportService(IAppDbFactory dbf, ICurrentUser me, IClock clock, IDataScope scope, IDirectory directory, StatementService statements)
{
    private const string Sales = "Kinh doanh", Ops = "Vận hành", Fleet = "Đội xe", Fwd = "Quốc tế", Fin = "Tài chính";

    public static readonly IReadOnlyList<ReportDef> Catalog =
    [
        new("sales.month", "Doanh thu, chi phí, lãi gộp theo tháng", Sales, "Từng tháng trong kỳ: số đơn giao, doanh thu, chi phí, lãi gộp, tỷ lệ lãi.", Permissions.ReportView, true),
        new("sales.customer", "Lãi gộp theo khách hàng", Sales, "Khách hàng có đơn giao trong kỳ, xếp theo doanh thu.", Permissions.ReportView, true),
        new("sales.mode", "Lãi gộp theo phương thức vận chuyển", Sales, "FTL, LTL, biển, hàng không, bộ biên giới, phát nhanh.", Permissions.ReportView, true),
        new("sales.staff", "Doanh số theo nhân viên kinh doanh", Sales, "Theo người phụ trách đơn: số đơn, doanh thu, lãi gộp.", Permissions.ReportView, true),
        new("sales.route", "Sản lượng và doanh thu theo tuyến", Sales, "Điểm đi → điểm đến: số đơn, khối lượng, doanh thu, lãi gộp.", Permissions.ReportView, true),
        new("sales.lowmargin", "Đơn lãi thấp (dưới 5%)", Sales, "Đơn giao trong kỳ có lãi gộp dưới 5% doanh thu hoặc lỗ.", Permissions.ReportView, true),
        new("sales.quote", "Tỷ lệ chốt báo giá", Sales, "Báo giá lập trong kỳ theo nhân viên: đã gửi, khách đồng ý, từ chối, hết hạn.", Permissions.ReportView, true),
        new("ops.ontime", "Giao đúng hẹn theo khách hàng", Ops, "Đơn giao trong kỳ có hẹn giao: đúng hẹn, trễ, số giờ trễ trung bình.", Permissions.ReportView, true),
        new("ops.late", "Đơn trễ hẹn chi tiết", Ops, "Đơn giao trễ trong kỳ và đơn đang quá hạn chưa giao.", Permissions.ReportView, true),
        new("ops.volume", "Sản lượng đơn hàng theo phương thức", Ops, "Đơn tạo trong kỳ: số đơn, kiện, kg, m³, số đơn huỷ.", Permissions.ReportView, true),
        new("fleet.vehicle", "Hiệu suất xe", Fleet, "Theo xe: chuyến hoàn thành, km, nhiên liệu, tiêu hao so với định mức, bảo dưỡng.", Permissions.ReportView),
        new("fleet.driver", "Chuyến và chi phí theo tài xế", Fleet, "Theo tài xế: chuyến hoàn thành, km, chi phí đã duyệt.", Permissions.ReportView),
        new("fleet.expense", "Chi phí tài xế theo loại", Fleet, "Các khoản tài xế ghi trong kỳ: đã duyệt, chờ duyệt, từ chối.", Permissions.ReportView),
        new("fleet.hire", "Thuê xe ngoài theo nhà xe", Fleet, "Chuyến thuê ngoài trong kỳ và cước thuê.", Permissions.ReportView),
        new("fwd.carrier", "Lô quốc tế theo hãng vận chuyển", Fwd, "Lô có ngày khởi hành trong kỳ theo hãng tàu / hãng bay: số lô, container, đơn.", Permissions.ReportView),
        new("fin.ar", "Tuổi nợ phải thu", Fin, "Dư nợ khách hàng tại thời điểm xem, theo số ngày quá hạn.", Permissions.FinanceView, true),
        new("fin.ap", "Tuổi nợ phải trả", Fin, "Dư nợ nhà cung cấp tại thời điểm xem, theo số ngày quá hạn.", Permissions.FinanceView),
        new("fin.cash", "Tiền đã thu, đã chi theo tháng", Fin, "Thanh toán đã xác nhận trong kỳ: thu từ khách, trả nhà cung cấp.", Permissions.FinanceView, true),
    ];

    public static ReportDef? Find(string code) => Catalog.FirstOrDefault(r => r.Code == code);

    /// <summary>Báo cáo người dùng hiện tại được xem.</summary>
    public IReadOnlyList<ReportDef> Available() => Catalog.Where(r => me.HasPermission(r.Permission) || (r.Permission == Permissions.FinanceView && me.HasPermission(Permissions.ReportView) && r.Code.StartsWith("fin."))).ToList();

    public async Task<ReportTable> RunAsync(string code, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var def = Find(code) ?? throw new NotFoundException("báo cáo");
        if (!Available().Contains(def)) throw new ForbiddenException();
        if (to < from) (from, to) = (to, from);
        if (to.DayNumber - from.DayNumber > 3 * 366) throw new ValidationException("Kỳ báo cáo tối đa 3 năm.");
        await using var db = dbf.Create();
        var owners = def.UsesScope ? (await scope.OwnersAsync(ct)).AsNullable() : null;
        var t = code switch
        {
            "sales.month" => await ByMonth(db, owners, from, to, ct),
            "sales.customer" => await Profit(db, owners, from, to, "Khách hàng", o => o.Customer, ct),
            "sales.mode" => await Profit(db, owners, from, to, "Phương thức", o => SalesText.Mode(o.Mode), ct),
            "sales.staff" => await ByStaff(db, owners, from, to, ct),
            "sales.route" => await ByRoute(db, owners, from, to, ct),
            "sales.lowmargin" => await LowMargin(db, owners, from, to, ct),
            "sales.quote" => await Quotes(db, owners, from, to, ct),
            "ops.ontime" => await OnTime(db, owners, from, to, ct),
            "ops.late" => await Late(db, owners, from, to, ct),
            "ops.volume" => await Volume(db, owners, from, to, ct),
            "fleet.vehicle" => await Vehicles(db, from, to, ct),
            "fleet.driver" => await Drivers(db, from, to, ct),
            "fleet.expense" => await Expenses(db, from, to, ct),
            "fleet.hire" => await Hire(db, from, to, ct),
            "fwd.carrier" => await Carriers(db, from, to, ct),
            "fin.ar" => await Ageing(StatementKind.Receivable, "Khách hàng", ct),
            "fin.ap" => await Ageing(StatementKind.Payable, "Nhà cung cấp", ct),
            "fin.cash" => await Cash(db, owners, from, to, ct),
            _ => throw new NotFoundException("báo cáo")
        };
        return t with { Title = def.Name, Note = t.Note ?? (code.StartsWith("fin.a") ? $"Tại ngày {clock.Today:dd/MM/yyyy}" : $"Từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}") };
    }

    // ============================== dữ liệu chung ==============================

    private sealed record QuoteRow(Guid? SalesUserId, QuoteStatus Status, decimal TotalVnd);
    private sealed record Delivered(Guid Id, string Code, string Customer, TransportMode Mode, Guid? SalesUserId, string From, string To, DateTime DeliveredAt, DateTime? Due, int Packages, decimal Kg, decimal Cbm);

    private static (DateTime A, DateTime B) Utc(DateOnly from, DateOnly to) => (VnTime.ToUtc(from, TimeOnly.MinValue), VnTime.ToUtc(to.AddDays(1), TimeOnly.MinValue));

    private static async Task<(List<Delivered> Rows, Dictionary<Guid, OrderPnl> Pnl)> DeliveredAsync(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (a, b) = Utc(from, to);
        var rows = await SalesScope.Orders(db.Set<TransportOrder>().AsNoTracking(), owners)
            .Where(o => o.DeliveredAt >= a && o.DeliveredAt < b && (o.Status == OrderStatus.Delivered || o.Status == OrderStatus.Completed))
            .Select(o => new Delivered(o.Id, o.Code, o.Customer!.Name, o.Mode, o.SalesUserId, o.Origin != null ? o.Origin.Name : o.PickupAddress, o.Destination != null ? o.Destination.Name : o.DeliveryAddress,
                o.DeliveredAt!.Value, o.DeliveryDue, o.Packages, o.GrossKg, o.Cbm))
            .ToListAsync(ct);
        return (rows, await ChargeService.PnlAsync(db, rows.Select(r => r.Id).ToList(), ct));
    }

    private static readonly ReportColumn[] ProfitCols = [new("orders", "Số đơn", K.Number), new("revenue", "Doanh thu", K.Money), new("cost", "Chi phí", K.Money), new("margin", "Lãi gộp", K.Money), new("rate", "Tỷ lệ lãi", K.Percent)];

    private static object?[] ProfitCells(string name, IEnumerable<Delivered> group, Dictionary<Guid, OrderPnl> pnl)
    {
        var l = group.ToList();
        decimal rev = l.Sum(o => pnl[o.Id].Revenue), cost = l.Sum(o => pnl[o.Id].Cost);
        return [name, l.Count, rev, cost, rev - cost, ReportTable.Rate(rev - cost, rev)];
    }

    private static ReportTable ProfitTable(string first, IReadOnlyList<object?[]> rows)
    {
        ReportColumn[] cols = [new("name", first), .. ProfitCols];
        return new ReportTable("", cols, rows, ReportTable.SumRow(cols, rows, (5, t => ReportTable.Rate((decimal)t[4]!, (decimal)t[2]!))));
    }

    // ============================== kinh doanh ==============================

    private static async Task<ReportTable> Profit(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, string first, Func<Delivered, string> key, CancellationToken ct)
    {
        var (rows, pnl) = await DeliveredAsync(db, owners, from, to, ct);
        return ProfitTable(first, rows.GroupBy(key).Select(g => ProfitCells(g.Key, g, pnl)).OrderByDescending(r => (decimal)r[2]!).ToList());
    }

    private static async Task<ReportTable> ByMonth(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (rows, pnl) = await DeliveredAsync(db, owners, from, to, ct);
        var months = new List<int>();
        for (var d = new DateOnly(from.Year, from.Month, 1); d <= to; d = d.AddMonths(1)) months.Add(Period.Of(d));
        return ProfitTable("Tháng", months.Select(p => ProfitCells(Period.Text(p), rows.Where(o => Period.Of(VnTime.DateOf(o.DeliveredAt)) == p), pnl)).ToList());
    }

    private async Task<ReportTable> ByStaff(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (rows, pnl) = await DeliveredAsync(db, owners, from, to, ct);
        var names = await directory.NamesAsync(rows.Where(r => r.SalesUserId != null).Select(r => r.SalesUserId!.Value).Distinct(), ct);
        return ProfitTable("Nhân viên", rows.GroupBy(r => r.SalesUserId is { } u ? names.GetValueOrDefault(u, "?") : "(chưa gán)").Select(g => ProfitCells(g.Key, g, pnl)).OrderByDescending(r => (decimal)r[2]!).ToList());
    }

    private static async Task<ReportTable> ByRoute(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (rows, pnl) = await DeliveredAsync(db, owners, from, to, ct);
        ReportColumn[] cols = [new("route", "Tuyến"), new("orders", "Số đơn", K.Number), new("kg", "Khối lượng (kg)", K.Number), new("cbm", "Thể tích (m³)", K.Number), new("revenue", "Doanh thu", K.Money), new("margin", "Lãi gộp", K.Money), new("rate", "Tỷ lệ lãi", K.Percent)];
        var data = rows.GroupBy(r => $"{r.From} → {r.To}").Select(g =>
        {
            decimal rev = g.Sum(o => pnl[o.Id].Revenue), m = g.Sum(o => pnl[o.Id].Margin);
            return new object?[] { g.Key, g.Count(), g.Sum(o => o.Kg), g.Sum(o => o.Cbm), rev, m, ReportTable.Rate(m, rev) };
        }).OrderByDescending(r => (int)r[1]!).ToList();
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data, (6, t => ReportTable.Rate((decimal)t[5]!, (decimal)t[4]!))));
    }

    private static async Task<ReportTable> LowMargin(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (rows, pnl) = await DeliveredAsync(db, owners, from, to, ct);
        ReportColumn[] cols = [new("code", "Đơn hàng"), new("customer", "Khách hàng"), new("mode", "Phương thức"), new("delivered", "Ngày giao", K.Date), new("revenue", "Doanh thu", K.Money), new("cost", "Chi phí", K.Money), new("margin", "Lãi gộp", K.Money), new("rate", "Tỷ lệ lãi", K.Percent)];
        var data = rows.Select(o => (o, p: pnl[o.Id])).Where(x => x.p.Revenue > 0 && x.p.Margin < x.p.Revenue * 0.05m || x.p.Margin < 0).OrderBy(x => x.p.Margin)
            .Select(x => new object?[] { x.o.Code, x.o.Customer, SalesText.Mode(x.o.Mode), VnTime.DateOf(x.o.DeliveredAt), x.p.Revenue, x.p.Cost, x.p.Margin, ReportTable.Rate(x.p.Margin, x.p.Revenue) }).ToList();
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data, (7, t => ReportTable.Rate((decimal)t[6]!, (decimal)t[4]!))));
    }

    private async Task<ReportTable> Quotes(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (a, b) = Utc(from, to);
        var q = await SalesScope.Quotes(db.Set<Quotation>().AsNoTracking(), owners).Where(x => x.CreatedAt >= a && x.CreatedAt < b && x.Status != QuoteStatus.Draft)
            .Select(x => new QuoteRow(x.SalesUserId, x.Status, x.TotalVnd)).ToListAsync(ct);
        var names = await directory.NamesAsync(q.Where(r => r.SalesUserId != null).Select(r => r.SalesUserId!.Value).Distinct(), ct);
        ReportColumn[] cols = [new("staff", "Nhân viên"), new("sent", "Đã gửi", K.Number), new("accepted", "Khách đồng ý", K.Number), new("rejected", "Từ chối", K.Number), new("expired", "Hết hạn", K.Number),
            new("open", "Đang chờ", K.Number), new("rate", "Tỷ lệ chốt", K.Percent), new("value", "Giá trị đồng ý (gồm VAT)", K.Money)];
        static object?[] Row(string name, IEnumerable<QuoteRow> g0)
        {
            var g = g0.ToList();
            int acc = g.Count(x => x.Status == QuoteStatus.Accepted), rej = g.Count(x => x.Status == QuoteStatus.Rejected), exp = g.Count(x => x.Status == QuoteStatus.Expired);
            return [name, g.Count, acc, rej, exp, g.Count(x => x.Status == QuoteStatus.Sent), ReportTable.Rate(acc, acc + rej + exp), g.Where(x => x.Status == QuoteStatus.Accepted).Sum(x => x.TotalVnd)];
        }
        var data = q.GroupBy(r => r.SalesUserId is { } u ? names.GetValueOrDefault(u, "?") : "(chưa gán)").Select(g => Row(g.Key, g)).OrderByDescending(r => (int)r[1]!).ToList();
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data, (6, t => ReportTable.Rate((decimal)t[2]!, (decimal)t[2]! + (decimal)t[3]! + (decimal)t[4]!))),
            "Tỷ lệ chốt = đồng ý ÷ (đồng ý + từ chối + hết hạn); báo giá đang chờ chưa tính.");
    }

    // ============================== vận hành ==============================

    private static async Task<ReportTable> OnTime(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (rows, _) = await DeliveredAsync(db, owners, from, to, ct);
        ReportColumn[] cols = [new("customer", "Khách hàng"), new("withDue", "Đơn có hẹn", K.Number), new("onTime", "Đúng hẹn", K.Number), new("late", "Trễ", K.Number), new("rate", "Tỷ lệ đúng hẹn", K.Percent), new("hours", "Trễ trung bình (giờ)", K.Number)];
        var data = rows.Where(r => r.Due is not null).GroupBy(r => r.Customer).Select(g =>
        {
            var late = g.Where(o => o.DeliveredAt > o.Due).ToList();
            int n = g.Count(), on = n - late.Count;
            return new object?[] { g.Key, n, on, late.Count, ReportTable.Rate(on, n), late.Count == 0 ? null : Math.Round((decimal)late.Average(o => (o.DeliveredAt - o.Due!.Value).TotalHours), 1) };
        }).OrderBy(r => (decimal?)r[4] ?? 100).ToList();
        var t = ReportTable.SumRow(cols, data, (4, x => ReportTable.Rate((decimal)x[2]!, (decimal)x[1]!)));
        t[5] = null;
        return new ReportTable("", cols, data, t);
    }

    private async Task<ReportTable> Late(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (a, b) = Utc(from, to); var now = clock.UtcNow;
        var q = await SalesScope.Orders(db.Set<TransportOrder>().AsNoTracking(), owners)
            .Where(o => o.DeliveryDue != null && o.Status != OrderStatus.Cancelled
                        && ((o.DeliveredAt >= a && o.DeliveredAt < b && o.DeliveredAt > o.DeliveryDue) || (o.DeliveredAt == null && o.DeliveryDue < now)))
            .Select(o => new { o.Code, Customer = o.Customer!.Name, o.Mode, o.Status, Due = o.DeliveryDue!.Value, o.DeliveredAt }).ToListAsync(ct);
        ReportColumn[] cols = [new("code", "Đơn hàng"), new("customer", "Khách hàng"), new("mode", "Phương thức"), new("due", "Hẹn giao", K.DateTime), new("delivered", "Giao lúc", K.DateTime), new("hours", "Trễ (giờ)", K.Number), new("status", "Trạng thái")];
        var data = q.Select(o => new object?[] { o.Code, o.Customer, SalesText.Mode(o.Mode), o.Due, o.DeliveredAt, Math.Round((decimal)((o.DeliveredAt ?? now) - o.Due).TotalHours, 1), o.DeliveredAt is null ? "Chưa giao" : SalesText.Status(o.Status) })
            .OrderByDescending(r => (decimal)r[5]!).ToList();
        return new ReportTable("", cols, data, null, $"Đơn giao trễ từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy} và đơn đang quá hạn tại thời điểm xem.");
    }

    private static async Task<ReportTable> Volume(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (a, b) = Utc(from, to);
        var q = await SalesScope.Orders(db.Set<TransportOrder>().AsNoTracking(), owners).Where(o => o.CreatedAt >= a && o.CreatedAt < b)
            .GroupBy(o => o.Mode).Select(g => new { g.Key, N = g.Count(), Pk = g.Sum(o => o.Packages), Kg = g.Sum(o => o.GrossKg), Cbm = g.Sum(o => o.Cbm), Cancel = g.Count(o => o.Status == OrderStatus.Cancelled) }).ToListAsync(ct);
        ReportColumn[] cols = [new("mode", "Phương thức"), new("orders", "Số đơn", K.Number), new("packages", "Số kiện", K.Number), new("kg", "Khối lượng (kg)", K.Number), new("cbm", "Thể tích (m³)", K.Number), new("cancelled", "Đơn huỷ", K.Number)];
        var data = q.OrderBy(x => x.Key).Select(x => new object?[] { SalesText.Mode(x.Key), x.N, x.Pk, x.Kg, x.Cbm, x.Cancel }).ToList();
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data), $"Đơn tạo từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}.");
    }

    // ============================== đội xe ==============================

    private static async Task<ReportTable> Vehicles(IAppDb db, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var v = await ReportService.VehiclesAsync(db, from, to, ct);
        ReportColumn[] cols = [new("plate", "Xe"), new("type", "Loại"), new("trips", "Chuyến", K.Number), new("km", "Km", K.Number), new("liters", "Nhiên liệu (lít)", K.Number), new("fuel", "Tiền nhiên liệu", K.Money),
            new("cons", "L/100 km", K.Number), new("norm", "Định mức", K.Number), new("maint", "Bảo dưỡng", K.Money)];
        var data = v.Select(x => new object?[] { x.Plate, x.Type, x.Trips, x.Km, x.Liters, x.FuelCost, x.Consumption, x.Norm, x.MaintenanceCost }).ToList();
        var t = ReportTable.SumRow(cols, data); t[6] = null; t[7] = null;
        return new ReportTable("", cols, data, t, "Tiêu hao tính từ các lần đổ nhiên liệu liên tiếp trong kỳ.");
    }

    private static async Task<ReportTable> Drivers(IAppDb db, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (a, b) = Utc(from, to);
        var trips = await db.Set<Trip>().AsNoTracking().Where(x => x.DriverId != null && x.Status == TripStatus.Completed && x.CompletedAt >= a && x.CompletedAt < b)
            .Select(x => new { x.Id, DriverId = x.DriverId!.Value, Name = x.Driver!.FullName, Km = x.EndOdometer != null && x.StartOdometer != null ? x.EndOdometer.Value - x.StartOdometer.Value : 0 }).ToListAsync(ct);
        var ids = trips.Select(t => t.Id).ToList();
        var exp = await db.Set<DriverExpense>().AsNoTracking().Where(e => ids.Contains(e.TripId) && e.Status == ExpenseStatus.Approved).GroupBy(e => e.TripId).Select(g => new { g.Key, S = g.Sum(e => e.Amount) }).ToDictionaryAsync(x => x.Key, x => x.S, ct);
        ReportColumn[] cols = [new("driver", "Tài xế"), new("trips", "Chuyến hoàn thành", K.Number), new("km", "Km", K.Number), new("expense", "Chi phí đã duyệt", K.Money), new("perTrip", "Chi phí / chuyến", K.Money)];
        var data = trips.GroupBy(t => t.Name).Select(g => { var e = g.Sum(t => exp.GetValueOrDefault(t.Id)); return new object?[] { g.Key, g.Count(), g.Sum(t => t.Km), e, Math.Round(e / g.Count(), 0) }; })
            .OrderByDescending(r => (int)r[1]!).ToList();
        var t = ReportTable.SumRow(cols, data, (4, x => (decimal)x[1]! == 0 ? null : Math.Round((decimal)x[3]! / (decimal)x[1]!, 0)));
        return new ReportTable("", cols, data, t);
    }

    private static async Task<ReportTable> Expenses(IAppDb db, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (a, b) = Utc(from, to);
        var q = await db.Set<DriverExpense>().AsNoTracking().Where(e => e.At >= a && e.At < b).Select(e => new { e.TypeId, e.Amount, e.Status }).ToListAsync(ct);
        var typeIds = q.Where(x => x.TypeId != null).Select(x => x.TypeId!.Value).Distinct().ToList();
        var types = await db.Set<CatalogItem>().AsNoTracking().Where(c => typeIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        ReportColumn[] cols = [new("type", "Loại chi phí"), new("count", "Số khoản", K.Number), new("total", "Tổng ghi", K.Money), new("approved", "Đã duyệt", K.Money), new("pending", "Chờ duyệt", K.Money), new("rejected", "Từ chối", K.Money)];
        var data = q.GroupBy(x => x.TypeId is { } t ? types.GetValueOrDefault(t, "Khác") : "Khác").Select(g => new object?[] { g.Key, g.Count(), g.Sum(x => x.Amount),
            g.Where(x => x.Status == ExpenseStatus.Approved).Sum(x => x.Amount), g.Where(x => x.Status == ExpenseStatus.Pending).Sum(x => x.Amount), g.Where(x => x.Status == ExpenseStatus.Rejected).Sum(x => x.Amount) })
            .OrderByDescending(r => (decimal)r[2]!).ToList();
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data));
    }

    private static async Task<ReportTable> Hire(IAppDb db, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (a, b) = Utc(from, to);
        var q = await db.Set<Trip>().AsNoTracking().Where(t => t.CarrierId != null && t.Status != TripStatus.Cancelled && t.PlannedStart >= a && t.PlannedStart < b)
            .GroupBy(t => t.Carrier!.Name).Select(g => new { g.Key, N = g.Count(), Done = g.Count(t => t.Status == TripStatus.Completed), Cost = g.Sum(t => t.HireCost) }).ToListAsync(ct);
        ReportColumn[] cols = [new("carrier", "Nhà xe"), new("trips", "Số chuyến", K.Number), new("done", "Đã hoàn thành", K.Number), new("cost", "Cước thuê (chưa VAT)", K.Money), new("avg", "Cước / chuyến", K.Money)];
        var data = q.OrderByDescending(x => x.Cost).Select(x => new object?[] { x.Key, x.N, x.Done, x.Cost, Math.Round(x.Cost / x.N, 0) }).ToList();
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data, (4, x => (decimal)x[1]! == 0 ? null : Math.Round((decimal)x[3]! / (decimal)x[1]!, 0))), "Chuyến thuê ngoài có giờ đi dự kiến trong kỳ.");
    }

    // ============================== quốc tế ==============================

    private static async Task<ReportTable> Carriers(IAppDb db, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (a, b) = Utc(from, to);
        var s = await db.Set<Shipment>().AsNoTracking().Where(x => x.Status != ShipmentStatus.Cancelled && (x.Atd ?? x.Etd) >= a && (x.Atd ?? x.Etd) < b)
            .Select(x => new { x.Id, x.Mode, Carrier = x.Carrier != null ? x.Carrier.Name : "(chưa chọn hãng)" }).ToListAsync(ct);
        var ids = s.Select(x => x.Id).ToList();
        var cont = await db.Set<ShipContainer>().Where(c => ids.Contains(c.ShipmentId)).GroupBy(c => c.ShipmentId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var ord = await db.Set<ShipmentOrder>().Where(c => ids.Contains(c.ShipmentId)).GroupBy(c => c.ShipmentId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        ReportColumn[] cols = [new("carrier", "Hãng vận chuyển"), new("mode", "Phương thức"), new("lots", "Số lô", K.Number), new("containers", "Container", K.Number), new("orders", "Số đơn", K.Number)];
        var data = s.GroupBy(x => (x.Carrier, x.Mode)).Select(g => new object?[] { g.Key.Carrier, SalesText.Mode(g.Key.Mode), g.Count(), g.Sum(x => cont.GetValueOrDefault(x.Id)), g.Sum(x => ord.GetValueOrDefault(x.Id)) })
            .OrderByDescending(r => (int)r[2]!).ToList();
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data), "Lô có ngày khởi hành (thực tế, hoặc dự kiến nếu chưa đi) trong kỳ.");
    }

    // ============================== tài chính ==============================

    private async Task<ReportTable> Ageing(StatementKind kind, string first, CancellationToken ct)
    {
        var rows = await statements.AgeingAsync(kind, ct);
        ReportColumn[] cols = [new("partner", first), new("notDue", "Chưa đến hạn", K.Money), new("d30", "Quá 1–30 ngày", K.Money), new("d60", "31–60 ngày", K.Money), new("d90", "61–90 ngày", K.Money), new("over", "Trên 90 ngày", K.Money), new("total", "Tổng dư nợ", K.Money)];
        var data = rows.Select(r => new object?[] { r.Name, r.NotDue, r.D30, r.D60, r.D90, r.Over90, r.Total }).ToList();
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data));
    }

    private static async Task<ReportTable> Cash(IAppDb db, List<Guid?>? owners, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var q = db.Set<Payment>().AsNoTracking().Where(p => p.Status == PaymentStatus.Confirmed && p.PaidOn >= from && p.PaidOn <= to);
        if (owners is not null) q = q.Where(p => p.Statement!.Kind == StatementKind.Payable || owners.Contains(p.Statement.Partner!.SalesUserId));
        var pays = await q.Select(p => new { p.PaidOn, p.Amount, p.Statement!.Kind }).ToListAsync(ct);
        ReportColumn[] cols = [new("month", "Tháng"), new("in", "Thu từ khách", K.Money), new("out", "Trả nhà cung cấp", K.Money), new("net", "Chênh lệch", K.Money), new("count", "Số giao dịch", K.Number)];
        var data = new List<object?[]>();
        for (var d = new DateOnly(from.Year, from.Month, 1); d <= to; d = d.AddMonths(1))
        {
            var m = pays.Where(p => p.PaidOn.Year == d.Year && p.PaidOn.Month == d.Month).ToList();
            decimal i = m.Where(p => p.Kind == StatementKind.Receivable).Sum(p => p.Amount), o = m.Where(p => p.Kind == StatementKind.Payable).Sum(p => p.Amount);
            data.Add([Period.Text(Period.Of(d)), i, o, i - o, m.Count]);
        }
        return new ReportTable("", cols, data, ReportTable.SumRow(cols, data));
    }
}
