using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Fleet;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Finance;

public sealed record MonthPoint(int Period, decimal Revenue, decimal Cost, int Orders);
public sealed record ProfitRow(string Name, int Orders, decimal Revenue, decimal Cost)
{
    public decimal Margin => Revenue - Cost;
    public decimal? Rate => Revenue == 0 ? null : Math.Round(Margin * 100 / Revenue, 1);
}
public sealed record VehicleReport(string Plate, string Type, int Trips, int Km, decimal Liters, decimal FuelCost, decimal? Consumption, decimal Norm, decimal MaintenanceCost);
public sealed record ReportSummary(int Period, int Created, int Delivered, int OnTime, int WithDue, int Late, decimal Revenue, decimal Cost, List<MonthPoint> Trend, List<ProfitRow> ByMode, List<ProfitRow> ByCustomer, List<VehicleReport> Vehicles, List<ProfitRow> LowMargin)
{
    public decimal? OnTimeRate => WithDue == 0 ? null : Math.Round(OnTime * 100m / WithDue, 1);
    public decimal Margin => Revenue - Cost;
}
public sealed record ManagerSnapshot(int Requested, int Waiting, int Running, int Late, int DeliveredToday, int PendingExpenses, decimal? MonthRevenue, decimal? MonthMargin, decimal? OnTimeRate, decimal? Receivable, decimal? Overdue);

/// <summary>Báo cáo theo đơn giao trong tháng: doanh thu, chi phí đã phân bổ, tỷ lệ đúng hẹn.</summary>
public sealed class ReportService(IAppDbFactory dbf, ICurrentUser me, IClock clock, TripService trips)
{
    private sealed record Row(Guid Id, string Code, string Customer, TransportMode Mode, DateTime DeliveredAt, DateTime? Due);

    private static async Task<List<Row>> DeliveredAsync(IAppDb db, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var a = VnTime.ToUtc(from, TimeOnly.MinValue); var b = VnTime.ToUtc(to.AddDays(1), TimeOnly.MinValue);
        return await db.Set<TransportOrder>().AsNoTracking().Where(o => o.DeliveredAt >= a && o.DeliveredAt < b && (o.Status == OrderStatus.Delivered || o.Status == OrderStatus.Completed))
            .Select(o => new Row(o.Id, o.Code, o.Customer!.Name, o.Mode, o.DeliveredAt!.Value, o.DeliveryDue)).ToListAsync(ct);
    }

    public async Task<ReportSummary> MonthAsync(int period, CancellationToken ct = default)
    {
        me.Require(Permissions.ReportView);
        var start = Period.Start(period); var end = Period.End(period); var first = start.AddMonths(-5);
        await using var db = dbf.Create();
        var all = await DeliveredAsync(db, first, end, ct);
        var pnl = await ChargeService.PnlAsync(db, all.Select(o => o.Id).ToList(), ct);
        var month = all.Where(o => VnTime.DateOf(o.DeliveredAt) >= start).ToList();
        var a = VnTime.ToUtc(start, TimeOnly.MinValue); var b = VnTime.ToUtc(end.AddDays(1), TimeOnly.MinValue); var now = clock.UtcNow;
        var created = await db.Set<TransportOrder>().CountAsync(o => o.CreatedAt >= a && o.CreatedAt < b, ct);
        var late = await db.Set<TransportOrder>().CountAsync(o => o.Status < OrderStatus.Delivered && o.DeliveryDue < now, ct);
        ProfitRow Sum(string name, IEnumerable<Row> x) { var l = x.ToList(); return new ProfitRow(name, l.Count, l.Sum(o => pnl[o.Id].Revenue), l.Sum(o => pnl[o.Id].Cost)); }
        var trend = Enumerable.Range(0, 6).Select(i => Period.Of(first.AddMonths(i))).Select(p => { var s = Sum("", all.Where(o => Period.Of(VnTime.DateOf(o.DeliveredAt)) == p)); return new MonthPoint(p, s.Revenue, s.Cost, s.Orders); }).ToList();
        var due = month.Where(o => o.Due is not null).ToList();
        var total = Sum("", month);
        return new ReportSummary(period, created, month.Count, due.Count(o => o.DeliveredAt <= o.Due), due.Count, late, total.Revenue, total.Cost, trend,
            month.GroupBy(o => o.Mode).OrderBy(g => g.Key).Select(g => Sum(SalesText.Mode(g.Key), g)).ToList(),
            month.GroupBy(o => o.Customer).Select(g => Sum(g.Key, g)).OrderByDescending(r => r.Revenue).Take(10).ToList(),
            await VehiclesAsync(db, start, end, ct),
            month.Select(o => new ProfitRow($"{o.Code} · {o.Customer}", 1, pnl[o.Id].Revenue, pnl[o.Id].Cost)).Where(r => r.Revenue > 0 && r.Margin < r.Revenue * 0.05m).OrderBy(r => r.Margin).Take(10).ToList());
    }

    internal static async Task<List<VehicleReport>> VehiclesAsync(IAppDb db, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var a = VnTime.ToUtc(from, TimeOnly.MinValue); var b = VnTime.ToUtc(to.AddDays(1), TimeOnly.MinValue);
        var vehicles = await db.Set<Vehicle>().AsNoTracking().OrderBy(v => v.Plate).ToListAsync(ct);
        var t = await db.Set<Trip>().AsNoTracking().Where(x => x.VehicleId != null && x.Status == TripStatus.Completed && x.CompletedAt >= a && x.CompletedAt < b).Select(x => new { x.VehicleId, x.StartOdometer, x.EndOdometer }).ToListAsync(ct);
        var f = await db.Set<FuelLog>().AsNoTracking().Where(x => x.At >= a && x.At < b).OrderBy(x => x.OdometerKm).Select(x => new { x.VehicleId, x.OdometerKm, x.Liters, x.Amount }).ToListAsync(ct);
        var m = await db.Set<Maintenance>().AsNoTracking().Where(x => x.Date >= from && x.Date <= to).GroupBy(x => x.VehicleId).Select(g => new { g.Key, Sum = g.Sum(x => x.Cost) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        return vehicles.Select(v =>
        {
            var tv = t.Where(x => x.VehicleId == v.Id).ToList(); var fv = f.Where(x => x.VehicleId == v.Id).ToList();
            return new VehicleReport(v.Plate, v.Type, tv.Count, tv.Sum(x => x is { StartOdometer: { } s, EndOdometer: { } e } ? e - s : 0), fv.Sum(x => x.Liters), fv.Sum(x => x.Amount), FleetService.Consumption(fv.Select(x => (x.OdometerKm, x.Liters)).ToList()), v.FuelNorm, m.GetValueOrDefault(v.Id));
        }).Where(r => r.Trips > 0 || r.Liters > 0 || r.MaintenanceCost > 0).OrderByDescending(r => r.Trips).ToList();
    }

    /// <summary>Số liệu trong ngày cho app quản lý. Số tiền chỉ trả về khi có quyền.</summary>
    public async Task<ManagerSnapshot> SnapshotAsync(CancellationToken ct = default)
    {
        me.RequireAny(Permissions.DispatchView, Permissions.ReportView);
        await using var db = dbf.Create();
        var now = clock.UtcNow; var today = clock.Today; var day = VnTime.ToUtc(today, TimeOnly.MinValue);
        var orders = db.Set<TransportOrder>().AsNoTracking();
        var waiting = me.HasPermission(Permissions.DispatchView) ? (await trips.CandidatesAsync(ct)).Count : 0;
        decimal? rev = null, margin = null, rate = null, ar = null, over = null;
        if (me.HasPermission(Permissions.ReportView)) { var m = await MonthAsync(Period.Of(today), ct); rev = m.Revenue; margin = m.Margin; rate = m.OnTimeRate; }
        if (me.HasPermission(Permissions.FinanceView))
        {
            var open = db.Set<Statement>().Where(s => s.Kind == StatementKind.Receivable && (s.Status == StatementStatus.Issued || s.Status == StatementStatus.PartiallyPaid));
            ar = await open.SumAsync(s => s.Total - s.Paid, ct); over = await open.Where(s => s.DueDate < today).SumAsync(s => s.Total - s.Paid, ct);
        }
        return new ManagerSnapshot(await orders.CountAsync(o => o.Status == OrderStatus.Requested, ct), waiting, await db.Set<Trip>().CountAsync(t => t.Status == TripStatus.InProgress, ct),
            await orders.CountAsync(o => o.Status < OrderStatus.Delivered && o.DeliveryDue < now, ct), await orders.CountAsync(o => o.DeliveredAt >= day, ct), await db.Set<DriverExpense>().CountAsync(e => e.Status == ExpenseStatus.Pending, ct), rev, margin, rate, ar, over);
    }
}
