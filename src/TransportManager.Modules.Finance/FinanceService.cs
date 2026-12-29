using System.Security.Cryptography;
using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Fleet;
using TransportManager.Modules.Forwarding;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TransportManager.Modules.Finance;

public sealed record ChargeView(Guid Id, ChargeSide Side, Guid? OrderId, Guid? ShipmentId, Guid? TripId, Guid PartnerId, string PartnerName, Guid? ChargeCodeId, string Description, DateOnly Date, decimal Quantity, decimal UnitPrice, string Currency,
    decimal ExchangeRate, decimal VatRate, decimal AmountVnd, decimal VatVnd, string? StatementCode);
public sealed record CostPart(string Label, decimal Amount);
public sealed record OrderPnl(decimal Revenue, List<CostPart> Costs)
{
    public decimal Cost => Costs.Sum(c => c.Amount);
    public decimal Margin => Revenue - Cost;
    public decimal? MarginRate => Revenue == 0 ? null : Math.Round(Margin * 100 / Revenue, 1);
}
public sealed record UnbilledPartner(Guid PartnerId, string Name, int Charges, decimal Total);
public sealed record UnbilledCharge(Guid Id, DateOnly Date, string? OrderCode, OrderStatus? OrderStatus, string Description, decimal AmountVnd, decimal VatVnd);
public sealed record StatementRow(Guid Id, string Code, StatementKind Kind, string PartnerName, DateOnly Date, DateOnly DueDate, decimal Total, decimal Paid, decimal Remaining, StatementStatus Status, bool Overdue, bool HasPending);
public sealed record StatementLine(DateOnly Date, string? OrderCode, string Description, decimal Quantity, decimal UnitPrice, string Currency, decimal ExchangeRate, decimal AmountVnd, decimal VatVnd);
public sealed record PaymentRow(Guid Id, Guid StatementId, string StatementCode, StatementKind Kind, string PartnerName, decimal Amount, PaymentMethod Method, DateOnly PaidOn, string? Reference, PaymentStatus Status, bool ReportedByCustomer, string? RejectReason);
public sealed record StatementDetail(Statement S, string PartnerName, string? TaxCode, string? Address, List<StatementLine> Lines, List<PaymentRow> Payments, bool Overdue);
public sealed record PaymentQr(string Payload, string? BankName, string AccountNo, string? AccountName, decimal Amount, string Content);
public sealed record AgeingRow(Guid PartnerId, string Name, decimal NotDue, decimal D30, decimal D60, decimal D90, decimal Over90)
{
    public decimal Total => NotDue + D30 + D60 + D90 + Over90;
}

/// <summary>Phân bổ chi phí chung theo tỷ lệ; dòng cuối nhận phần lẻ để tổng không đổi.</summary>
public static class Allocation
{
    public static List<decimal> Split(decimal total, IReadOnlyList<decimal> weights)
    {
        if (weights.Count == 0) return [];
        var sum = weights.Sum();
        var w = sum > 0 ? weights : weights.Select(_ => 1m).ToList();
        if (sum <= 0) sum = w.Count;
        var r = w.Select(x => Money.Round(total * x / sum)).ToList();
        r[^1] += total - r.Sum();
        return r;
    }
}

public sealed class ChargeService(IAppDbFactory dbf, ICurrentUser me, IClock clock)
{
    private void RequireView() => me.RequireAny(Permissions.FinanceView, Permissions.FinanceManage, Permissions.SalesManage, Permissions.ForwardingManage);
    private void RequireEdit(ChargeSide side) { if (side == ChargeSide.Revenue) me.RequireAny(Permissions.FinanceManage, Permissions.SalesManage); else me.RequireAny(Permissions.FinanceManage, Permissions.ForwardingManage); }

    public async Task<List<ChargeView>> ListAsync(Guid? orderId, Guid? shipmentId, CancellationToken ct = default)
    {
        RequireView();
        if (orderId is null && shipmentId is null) return [];
        await using var db = dbf.Create();
        var q = db.Set<Charge>().AsNoTracking();
        q = orderId is { } o ? q.Where(c => c.OrderId == o) : q.Where(c => c.ShipmentId == shipmentId);
        return await q.OrderBy(c => c.Side).ThenBy(c => c.Date).ThenBy(c => c.CreatedAt).Select(c => new ChargeView(c.Id, c.Side, c.OrderId, c.ShipmentId, c.TripId, c.PartnerId, c.Partner!.Name, c.ChargeCodeId, c.Description, c.Date, c.Quantity, c.UnitPrice, c.Currency, c.ExchangeRate,
            c.VatRate, c.AmountVnd, c.VatVnd, db.Set<Statement>().Where(s => s.Id == c.StatementId).Select(s => s.Code).FirstOrDefault())).ToListAsync(ct);
    }

    public async Task SaveAsync(Charge m, CancellationToken ct = default)
    {
        RequireEdit(m.Side);
        var cur = (m.Currency ?? "").Trim().ToUpperInvariant();
        new Guard().Require(m.OrderId is null != m.ShipmentId is null, "OrderId", "Phí phải gắn với một đơn hoặc một lô.").Require(m.Side == ChargeSide.Cost || m.OrderId is not null, "OrderId", "Doanh thu phải gắn với đơn hàng.")
            .Require(m.Side == ChargeSide.Revenue || m.PartnerId != Guid.Empty, "PartnerId", "Chọn nhà cung cấp.").NotEmpty(m.Description, "Description", "Diễn giải").Require(m.Quantity > 0, "Quantity", "Số lượng phải lớn hơn 0.")
            .Require(m.UnitPrice != 0, "UnitPrice", "Nhập đơn giá.").Require(cur.Length == 3, "Currency", "Loại tiền gồm 3 chữ cái.").Require(m.VatRate is >= 0 and <= 20, "VatRate", "VAT từ 0 đến 20%.").ThrowIfInvalid();
        await using var db = dbf.Create();
        var e = await db.Set<Charge>().FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (e is null) { e = new Charge { Side = m.Side, OrderId = m.OrderId, ShipmentId = m.ShipmentId }; db.Set<Charge>().Add(e); }
        else
        {
            RequireEdit(e.Side);
            if (e.StatementId is not null) throw new AppException("Khoản này đã lên bảng kê, không sửa được.");
            if (e.TripId is not null) throw new AppException("Cước thuê xe sửa ở chuyến xe.");
        }
        if (e.OrderId is { } oid)
        {
            var o = await db.Set<TransportOrder>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == oid, ct) ?? throw new NotFoundException("đơn hàng");
            if (o.Status is OrderStatus.Cancelled) throw new AppException("Đơn đã huỷ.");
            if (o.Status == OrderStatus.Completed && !me.HasPermission(Permissions.FinanceManage)) throw new AppException("Đơn đã hoàn tất, chỉ kế toán sửa được phí.");
            if (e.Side == ChargeSide.Revenue) m.PartnerId = o.CustomerId;
        }
        else if (!await db.Set<Shipment>().AnyAsync(x => x.Id == e.ShipmentId && x.Status != ShipmentStatus.Cancelled, ct)) throw new NotFoundException("lô hàng");
        if (!await db.Set<Partner>().AnyAsync(p => p.Id == m.PartnerId, ct)) throw new ValidationException("Đối tác không hợp lệ.");
        e.PartnerId = m.PartnerId; e.ChargeCodeId = m.ChargeCodeId; e.Description = m.Description.Trim(); e.Date = m.Date == default ? clock.Today : m.Date; e.Quantity = m.Quantity; e.UnitPrice = m.UnitPrice; e.Currency = cur; e.VatRate = m.VatRate;
        e.ExchangeRate = cur == "VND" ? 1 : m.ExchangeRate > 1 ? m.ExchangeRate : await LocationService.RateAsync(db, cur, e.Date, ct);
        e.Recalculate();
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var e = await db.Set<Charge>().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("khoản phí");
        RequireEdit(e.Side);
        if (e.StatementId is not null) throw new AppException("Khoản này đã lên bảng kê, không xoá được.");
        if (e.TripId is not null) throw new AppException("Cước thuê xe sửa ở chuyến xe.");
        db.Set<Charge>().Remove(e);
        await db.SaveChangesAsync(ct);
    }

    public async Task<OrderPnl> PnlAsync(Guid orderId, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceView);
        await using var db = dbf.Create();
        return (await PnlAsync(db, [orderId], ct)).GetValueOrDefault(orderId) ?? new OrderPnl(0, []);
    }

    /// <summary>
    /// Lãi lỗ từng đơn: doanh thu trừ chi phí riêng, chi phí lô quốc tế (chia theo số lượng tính cước)
    /// và chi phí chuyến xe gồm cước thuê, chi phí tài xế đã duyệt, nhiên liệu (chia theo kg).
    /// </summary>
    internal static async Task<Dictionary<Guid, OrderPnl>> PnlAsync(IAppDb db, IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
    {
        var ids = orderIds.ToList();
        var parts = ids.ToDictionary(i => i, _ => new List<CostPart>());
        var direct = await db.Set<Charge>().AsNoTracking().Where(c => c.OrderId != null && ids.Contains(c.OrderId.Value)).Select(c => new { OrderId = c.OrderId!.Value, c.Side, c.AmountVnd }).ToListAsync(ct);
        foreach (var g in direct.Where(c => c.Side == ChargeSide.Cost).GroupBy(c => c.OrderId)) parts[g.Key].Add(new CostPart("Chi phí riêng của đơn", g.Sum(c => c.AmountVnd)));

        var shipIds = await db.Set<ShipmentOrder>().Where(s => ids.Contains(s.OrderId)).Select(s => s.ShipmentId).Distinct().ToListAsync(ct);
        if (shipIds.Count > 0)
        {
            var costs = await db.Set<Charge>().Where(c => c.ShipmentId != null && shipIds.Contains(c.ShipmentId.Value)).GroupBy(c => c.ShipmentId!.Value).Select(g => new { g.Key, Sum = g.Sum(c => c.AmountVnd) }).ToListAsync(ct);
            var members = await db.Set<ShipmentOrder>().Where(s => shipIds.Contains(s.ShipmentId)).Select(s => new { s.ShipmentId, s.Shipment!.Code, s.OrderId, W = s.Order!.ChargeableQty }).ToListAsync(ct);
            foreach (var c in costs)
            {
                var m = members.Where(x => x.ShipmentId == c.Key).OrderBy(x => x.OrderId).ToList();
                var split = Allocation.Split(c.Sum, m.Select(x => x.W).ToList());
                for (var i = 0; i < m.Count; i++) if (parts.TryGetValue(m[i].OrderId, out var l)) l.Add(new CostPart($"Lô quốc tế {m[i].Code}", split[i]));
            }
        }

        var tripIds = await db.Set<TripStop>().Where(s => ids.Contains(s.OrderId)).Join(db.Set<Trip>().Where(t => t.Status != TripStatus.Cancelled), s => s.TripId, t => t.Id, (s, t) => t.Id).Distinct().ToListAsync(ct);
        if (tripIds.Count > 0)
        {
            var hire = await db.Set<Charge>().Where(c => c.TripId != null && tripIds.Contains(c.TripId.Value)).GroupBy(c => c.TripId!.Value).Select(g => new { g.Key, Sum = g.Sum(c => c.AmountVnd) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
            var exp = await db.Set<DriverExpense>().Where(e => tripIds.Contains(e.TripId) && e.Status == ExpenseStatus.Approved).GroupBy(e => e.TripId).Select(g => new { g.Key, Sum = g.Sum(e => e.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
            var fuel = await db.Set<FuelLog>().Where(f => f.TripId != null && tripIds.Contains(f.TripId.Value)).GroupBy(f => f.TripId!.Value).Select(g => new { g.Key, Sum = g.Sum(f => f.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
            var codes = await db.Set<Trip>().Where(t => tripIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Code, ct);
            var members = await db.Set<TripStop>().Where(s => tripIds.Contains(s.TripId) && s.Kind == StopKind.Pickup).Select(s => new { s.TripId, s.OrderId, W = s.Order!.GrossKg }).ToListAsync(ct);
            foreach (var t in tripIds)
            {
                var m = members.Where(x => x.TripId == t).OrderBy(x => x.OrderId).ToList();
                void Add(string label, decimal total)
                {
                    if (total == 0) return;
                    var split = Allocation.Split(total, m.Select(x => x.W).ToList());
                    for (var i = 0; i < m.Count; i++) if (parts.TryGetValue(m[i].OrderId, out var l)) l.Add(new CostPart($"{label} {codes[t]}", split[i]));
                }
                Add("Thuê xe chuyến", hire.GetValueOrDefault(t)); Add("Chi phí tài xế chuyến", exp.GetValueOrDefault(t)); Add("Nhiên liệu chuyến", fuel.GetValueOrDefault(t));
            }
        }
        return ids.ToDictionary(i => i, i => new OrderPnl(direct.Where(c => c.OrderId == i && c.Side == ChargeSide.Revenue).Sum(c => c.AmountVnd), parts[i]));
    }
}

public sealed class StatementService(IAppDbFactory dbf, ICurrentUser me, IClock clock, INotificationService notify, IDirectory directory, IDataScope scope)
{
    public static string StatusName(StatementStatus s) => s switch { StatementStatus.Draft => "Nháp", StatementStatus.Issued => "Chờ thanh toán", StatementStatus.PartiallyPaid => "Trả một phần", StatementStatus.Paid => "Đã thanh toán", _ => "Đã huỷ" };
    public static string MethodName(PaymentMethod m) => m switch { PaymentMethod.BankTransfer => "Chuyển khoản", PaymentMethod.Cash => "Tiền mặt", _ => "Bù trừ" };
    public static string PaymentStatusName(PaymentStatus s) => s switch { PaymentStatus.Pending => "Chờ xác nhận", PaymentStatus.Confirmed => "Đã xác nhận", _ => "Từ chối" };

    /// <summary>Phạm vi dữ liệu: bảng kê phải thu theo người phụ trách khách hàng; phải trả (nhà cung cấp) không giới hạn.</summary>
    private async Task<IQueryable<Statement>> Scoped(IQueryable<Statement> q, CancellationToken ct)
    {
        var o = me.IsCustomer ? null : (await scope.OwnersAsync(ct)).AsNullable();
        return o is null ? q : q.Where(s => s.Kind == StatementKind.Payable || o.Contains(s.Partner!.SalesUserId));
    }

    private async Task<IQueryable<Charge>> ScopedCharges(IQueryable<Charge> q, CancellationToken ct)
    {
        var o = (await scope.OwnersAsync(ct)).AsNullable();
        return o is null ? q : q.Where(c => c.Side == ChargeSide.Cost || o.Contains(c.Partner!.SalesUserId));
    }

    /// <summary>Dòng chưa lên bảng kê. Phải thu chỉ lấy đơn đã giao, trừ khi chọn cả đơn đang chạy.</summary>
    private static IQueryable<Charge> Unbilled(IAppDb db, StatementKind kind, bool includeRunning)
    {
        var side = kind == StatementKind.Receivable ? ChargeSide.Revenue : ChargeSide.Cost;
        var q = db.Set<Charge>().AsNoTracking().Where(c => c.Side == side && c.StatementId == null && (c.OrderId == null || c.Order!.Status != OrderStatus.Cancelled));
        if (kind == StatementKind.Receivable && !includeRunning) q = q.Where(c => c.Order!.Status == OrderStatus.Delivered || c.Order.Status == OrderStatus.Completed);
        return q;
    }

    public async Task<List<UnbilledPartner>> UnbilledPartnersAsync(StatementKind kind, bool includeRunning, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceView);
        await using var db = dbf.Create();
        var g = await (await ScopedCharges(Unbilled(db, kind, includeRunning), ct)).GroupBy(c => c.PartnerId).Select(x => new { x.Key, N = x.Count(), Sum = x.Sum(c => c.AmountVnd + c.VatVnd) }).ToListAsync(ct);
        var ids = g.Select(x => x.Key).ToList();
        var names = await db.Set<Partner>().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        return g.Select(x => new UnbilledPartner(x.Key, names[x.Key], x.N, x.Sum)).OrderByDescending(x => x.Total).ToList();
    }

    public async Task<List<UnbilledCharge>> UnbilledChargesAsync(StatementKind kind, Guid partnerId, bool includeRunning, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceView);
        await using var db = dbf.Create();
        return await (await ScopedCharges(Unbilled(db, kind, includeRunning), ct)).Where(c => c.PartnerId == partnerId).OrderBy(c => c.Date).Select(c => new UnbilledCharge(c.Id, c.Date,
            c.OrderId != null ? c.Order!.Code : c.TripId != null ? db.Set<Trip>().Where(t => t.Id == c.TripId).Select(t => t.Code).FirstOrDefault() : db.Set<Shipment>().Where(s => s.Id == c.ShipmentId).Select(s => s.Code).FirstOrDefault(),
            c.OrderId != null ? c.Order!.Status : null, c.Description, c.AmountVnd, c.VatVnd)).ToListAsync(ct);
    }

    public async Task<Guid> CreateAsync(StatementKind kind, Guid partnerId, List<Guid> chargeIds, DateOnly date, string? note, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceManage);
        if (chargeIds.Count == 0) throw new ValidationException("Chọn ít nhất một khoản.");
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var p = await db.Set<Partner>().FirstOrDefaultAsync(x => x.Id == partnerId, ct) ?? throw new NotFoundException("đối tác");
        if (kind == StatementKind.Receivable && (await scope.OwnersAsync(ct)).AsNullable() is { } owners && !owners.Contains(p.SalesUserId)) throw new ForbiddenException("Khách hàng này không thuộc phạm vi bạn phụ trách.");
        var s = new Statement { Code = await Numbering.NextAsync(db, kind == StatementKind.Receivable ? "PT" : "TR", clock.Today, ct), Kind = kind, PartnerId = partnerId, Date = date, DueDate = date.AddDays(p.PaymentTermDays), PaymentRef = NewRef(), Note = TextUtil.Trim(note) };
        db.Set<Statement>().Add(s);
        await db.SaveChangesAsync(ct);
        var ids = chargeIds.Distinct().ToList();
        // điều kiện StatementId == null trong câu UPDATE: hai kế toán lập cùng lúc không gom trùng
        var open = await Unbilled(db, kind, true).Where(c => c.PartnerId == partnerId && ids.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct);
        var n = await db.Set<Charge>().Where(c => open.Contains(c.Id) && c.StatementId == null).ExecuteUpdateAsync(x => x.SetProperty(c => c.StatementId, s.Id), ct);
        if (n != ids.Count) throw new AppException("Có khoản đã được lên bảng kê khác. Tải lại danh sách.");
        var sums = await db.Set<Charge>().Where(c => c.StatementId == s.Id).GroupBy(c => 1).Select(g => new { A = g.Sum(c => c.AmountVnd), V = g.Sum(c => c.VatVnd) }).FirstAsync(ct);
        s.Amount = sums.A; s.Vat = sums.V; s.Total = sums.A + sums.V;
        if (s.Total <= 0) throw new ValidationException("Tổng bảng kê phải lớn hơn 0.");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return s.Id;
    }

    private static string NewRef() { const string c = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; return "VC" + new string(Enumerable.Range(0, 8).Select(_ => c[RandomNumberGenerator.GetInt32(c.Length)]).ToArray()); }

    public async Task IssueAsync(Guid id, string? externalInvoiceNo = null, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceManage);
        await using var db = dbf.Create();
        var s = await (await Scoped(db.Set<Statement>(), ct)).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("bảng kê");
        if (s.Status != StatementStatus.Draft) throw new AppException("Bảng kê đã phát hành.");
        s.Status = StatementStatus.Issued; s.ExternalInvoiceNo = TextUtil.Trim(externalInvoiceNo) ?? s.ExternalInvoiceNo;
        await db.SaveChangesAsync(ct);
        if (s.Kind == StatementKind.Receivable) await notify.NotifyAsync(await directory.CustomerUsersAsync(s.PartnerId, ct), $"Bảng kê {s.Code}", $"{s.Total:N0} đ, hạn thanh toán {s.DueDate:dd/MM/yyyy}.", $"app://statement/{s.Id}", "finance", sendEmail: true, ct: ct);
    }

    /// <summary>Huỷ bảng kê chưa có tiền: trả các dòng phí về trạng thái chưa lên bảng kê.</summary>
    public async Task CancelAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceManage);
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var s = await (await Scoped(db.Set<Statement>(), ct)).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("bảng kê");
        if (s.Status == StatementStatus.Cancelled) return;
        if (s.Paid > 0 || await db.Set<Payment>().AnyAsync(p => p.StatementId == id && p.Status == PaymentStatus.Pending, ct)) throw new AppException("Bảng kê đã có thanh toán, không huỷ được.");
        s.Status = StatementStatus.Cancelled;
        await db.Set<Charge>().Where(c => c.StatementId == id).ExecuteUpdateAsync(x => x.SetProperty(c => c.StatementId, (Guid?)null), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<PagedResult<StatementRow>> ListAsync(StatementKind kind, StatementStatus? status, bool overdueOnly, string? search, int page, int pageSize = 30, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var today = clock.Today;
        var q = db.Set<Statement>().AsNoTracking();
        if (me.IsCustomer) { var pid = me.RequirePartner(); q = q.Where(s => s.PartnerId == pid && s.Kind == StatementKind.Receivable && s.Status != StatementStatus.Draft && s.Status != StatementStatus.Cancelled); }
        else { me.Require(Permissions.FinanceView); q = (await Scoped(q, ct)).Where(s => s.Kind == kind); }
        if (status is { } st) q = q.Where(s => s.Status == st);
        if (overdueOnly) q = q.Where(s => s.DueDate < today && (s.Status == StatementStatus.Issued || s.Status == StatementStatus.PartiallyPaid));
        if (!string.IsNullOrWhiteSpace(search)) { var p = $"%{TextUtil.Normalize(search)}%"; q = q.Where(s => EF.Functions.ILike(s.Code, p) || EF.Functions.ILike(s.PaymentRef, p) || EF.Functions.ILike(EF.Functions.Unaccent(s.Partner!.Name), p)); }
        return await q.OrderByDescending(s => s.Date).ThenByDescending(s => s.CreatedAt).Select(s => new StatementRow(s.Id, s.Code, s.Kind, s.Partner!.Name, s.Date, s.DueDate, s.Total, s.Paid, s.Total - s.Paid, s.Status,
            s.DueDate < today && (s.Status == StatementStatus.Issued || s.Status == StatementStatus.PartiallyPaid), db.Set<Payment>().Any(p => p.StatementId == s.Id && p.Status == PaymentStatus.Pending))).ToPagedAsync(page, pageSize, ct);
    }

    private async Task<Statement> LoadAsync(IAppDb db, Guid id, bool tracking, CancellationToken ct)
    {
        var q = db.Set<Statement>().Include(s => s.Partner).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        if (!me.IsCustomer) { me.Require(Permissions.FinanceView); q = await Scoped(q, ct); }
        var s = await q.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("bảng kê");
        if (me.IsCustomer) { if (s.PartnerId != me.PartnerId || s.Kind != StatementKind.Receivable || s.Status is StatementStatus.Draft or StatementStatus.Cancelled) throw new NotFoundException("bảng kê"); }
        else me.Require(Permissions.FinanceView);
        return s;
    }

    public async Task<StatementDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var s = await LoadAsync(db, id, false, ct);
        var lines = await db.Set<Charge>().AsNoTracking().Where(c => c.StatementId == id).OrderBy(c => c.Date).ThenBy(c => c.CreatedAt).Select(c => new StatementLine(c.Date,
            c.OrderId != null ? c.Order!.Code : c.TripId != null ? db.Set<Trip>().Where(t => t.Id == c.TripId).Select(t => t.Code).FirstOrDefault() : db.Set<Shipment>().Where(x => x.Id == c.ShipmentId).Select(x => x.Code).FirstOrDefault(),
            c.Description, c.Quantity, c.UnitPrice, c.Currency, c.ExchangeRate, c.AmountVnd, c.VatVnd)).ToListAsync(ct);
        var pays = await PaymentRows(db.Set<Payment>().Where(p => p.StatementId == id)).ToListAsync(ct);
        return new StatementDetail(s, s.Partner!.Name, s.Partner.TaxCode, s.Partner.Address, lines, pays, s.IsOpen && s.DueDate < clock.Today);
    }

    private static IQueryable<PaymentRow> PaymentRows(IQueryable<Payment> q) => q.AsNoTracking().OrderBy(p => p.Status != PaymentStatus.Pending).ThenByDescending(p => p.PaidOn).ThenByDescending(p => p.CreatedAt)
        .Select(p => new PaymentRow(p.Id, p.StatementId, p.Statement!.Code, p.Statement.Kind, p.Statement.Partner!.Name, p.Amount, p.Method, p.PaidOn, p.Reference, p.Status, p.ReportedByCustomer, p.RejectReason));

    public async Task<PagedResult<PaymentRow>> PaymentsAsync(StatementKind? kind, PaymentStatus? status, int page, int pageSize = 40, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceView);
        await using var db = dbf.Create();
        var o = (await scope.OwnersAsync(ct)).AsNullable();
        var q = db.Set<Payment>().AsQueryable();
        if (o is not null) q = q.Where(p => p.Statement!.Kind == StatementKind.Payable || o.Contains(p.Statement.Partner!.SalesUserId));
        if (kind is { } k) q = q.Where(p => p.Statement!.Kind == k);
        if (status is { } s) q = q.Where(p => p.Status == s);
        return await PaymentRows(q).ToPagedAsync(page, pageSize, ct);
    }

    /// <summary>Kế toán ghi thanh toán: xác nhận ngay.</summary>
    public async Task RecordPaymentAsync(Guid statementId, decimal amount, PaymentMethod method, DateOnly paidOn, string? reference, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceManage);
        if (paidOn > clock.Today) throw new ValidationException("Ngày thanh toán không được ở tương lai.");
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(db, statementId, ct);
        var s = await LoadAsync(db, statementId, true, ct);
        Check(s, amount);
        db.Set<Payment>().Add(new Payment { StatementId = s.Id, Amount = amount, Method = method, PaidOn = paidOn, Reference = TextUtil.Trim(reference), Status = PaymentStatus.Confirmed, ConfirmedBy = me.UserId });
        Apply(s, amount);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await PaidNotice(s, amount, ct);
    }

    private static async Task LockAsync(IAppDb db, Guid id, CancellationToken ct) => await db.Database.ExecuteSqlAsync($"SELECT 1 FROM finance.statements WHERE id = {id} FOR UPDATE", ct);
    private static void Check(Statement s, decimal amount)
    {
        if (!s.IsOpen) throw new AppException("Bảng kê chưa phát hành, đã thanh toán đủ hoặc đã huỷ.");
        if (amount <= 0) throw new ValidationException("Số tiền phải lớn hơn 0.");
        if (amount > s.Remaining) throw new ValidationException($"Số tiền vượt phần còn lại {s.Remaining:N0} đ.");
    }
    private static void Apply(Statement s, decimal amount) { s.Paid += amount; s.Status = s.Paid >= s.Total ? StatementStatus.Paid : StatementStatus.PartiallyPaid; }
    private async Task PaidNotice(Statement s, decimal amount, CancellationToken ct)
    {
        if (s.Kind == StatementKind.Receivable) await notify.NotifyAsync(await directory.CustomerUsersAsync(s.PartnerId, ct), $"Đã nhận thanh toán {s.Code}", $"{amount:N0} đ. {(s.Remaining > 0 ? $"Còn lại {s.Remaining:N0} đ." : "Đã thanh toán đủ.")}", $"app://statement/{s.Id}", "finance", ct: ct);
    }

    /// <summary>Khách báo đã chuyển khoản: chờ kế toán đối soát.</summary>
    public async Task ReportPaymentAsync(Guid statementId, decimal amount, string? reference, CancellationToken ct = default)
    {
        me.RequirePartner();
        await using var db = dbf.Create();
        var s = await LoadAsync(db, statementId, false, ct);
        Check(s, amount);
        if (await db.Set<Payment>().AnyAsync(p => p.StatementId == statementId && p.Status == PaymentStatus.Pending, ct)) throw new AppException("Đang có một khoản chờ xác nhận.");
        db.Set<Payment>().Add(new Payment { StatementId = s.Id, Amount = Money.Round(amount), Method = PaymentMethod.BankTransfer, PaidOn = clock.Today, Reference = TextUtil.Trim(reference), ReportedByCustomer = true });
        await db.SaveChangesAsync(ct);
        await notify.NotifyAsync(await directory.StaffWithPermissionAsync(Permissions.FinanceManage, ct), $"{s.Partner!.Name} báo đã chuyển khoản", $"{s.Code}: {amount:N0} đ, nội dung {s.PaymentRef}.", "/finance/payments", "finance", ct: ct);
    }

    public async Task DecidePaymentAsync(Guid paymentId, bool confirm, string? reason, CancellationToken ct = default)
    {
        me.Require(Permissions.FinanceApprove);
        if (!confirm && string.IsNullOrWhiteSpace(reason)) throw new ValidationException("Nhập lý do từ chối.");
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var sid = await db.Set<Payment>().Where(p => p.Id == paymentId).Select(p => (Guid?)p.StatementId).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("thanh toán");
        if (!await (await Scoped(db.Set<Statement>(), ct)).AnyAsync(s => s.Id == sid, ct)) throw new NotFoundException("thanh toán");
        await LockAsync(db, sid, ct);
        var p = await db.Set<Payment>().Include(x => x.Statement).FirstAsync(x => x.Id == paymentId, ct);
        if (p.Status != PaymentStatus.Pending) throw new AppException("Khoản này đã được xử lý.");
        var s = p.Statement!;
        if (confirm) { Check(s, p.Amount); p.Status = PaymentStatus.Confirmed; p.ConfirmedBy = me.UserId; Apply(s, p.Amount); }
        else { p.Status = PaymentStatus.Rejected; p.RejectReason = reason!.Trim(); }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (confirm) await PaidNotice(s, p.Amount, ct);
        else await notify.NotifyAsync(await directory.CustomerUsersAsync(s.PartnerId, ct), $"Chưa đối soát được thanh toán {s.Code}", p.RejectReason!, $"app://statement/{s.Id}", "finance", ct: ct);
    }

    public async Task<PaymentQr?> QrAsync(Guid statementId, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var s = await LoadAsync(db, statementId, false, ct);
        if (!s.IsOpen || s.Kind != StatementKind.Receivable) return null;
        var c = await CompanyService.LoadAsync(db, ct);
        if (string.IsNullOrWhiteSpace(c.BankBin) || string.IsNullOrWhiteSpace(c.BankAccountNo)) return null;
        return new PaymentQr(VietQr.Build(c.BankBin, c.BankAccountNo, s.Remaining, s.PaymentRef), c.BankName, c.BankAccountNo, c.BankAccountName, s.Remaining, s.PaymentRef);
    }

    /// <summary>Tuổi nợ theo số ngày quá hạn.</summary>
    public async Task<List<AgeingRow>> AgeingAsync(StatementKind kind, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.FinanceView, Permissions.ReportView);
        await using var db = dbf.Create();
        var today = clock.Today;
        var rows = await (await Scoped(db.Set<Statement>().AsNoTracking(), ct)).Where(s => s.Kind == kind && (s.Status == StatementStatus.Issued || s.Status == StatementStatus.PartiallyPaid)).Select(s => new { s.PartnerId, s.Partner!.Name, s.DueDate, Left = s.Total - s.Paid }).ToListAsync(ct);
        decimal Sum(IEnumerable<(int Days, decimal Left)> x, int from, int to) => x.Where(i => i.Days >= from && i.Days <= to).Sum(i => i.Left);
        return rows.GroupBy(r => (r.PartnerId, r.Name)).Select(g =>
        {
            var x = g.Select(r => (today.DayNumber - r.DueDate.DayNumber, r.Left)).ToList();
            return new AgeingRow(g.Key.PartnerId, g.Key.Name, Sum(x, int.MinValue, 0), Sum(x, 1, 30), Sum(x, 31, 60), Sum(x, 61, 90), Sum(x, 91, int.MaxValue));
        }).OrderByDescending(r => r.Total).ToList();
    }
}

/// <summary>Dư nợ dùng xét hạn mức: bảng kê chưa thu + doanh thu chưa lên bảng kê của đơn đã xác nhận.</summary>
internal sealed class ReceivableQuery(IAppDbFactory dbf) : IReceivableQuery
{
    public async Task<decimal> OutstandingAsync(Guid partnerId, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var billed = await db.Set<Statement>().Where(s => s.PartnerId == partnerId && s.Kind == StatementKind.Receivable && s.Status != StatementStatus.Cancelled).SumAsync(s => s.Total - s.Paid, ct);
        var open = await db.Set<Charge>().Where(c => c.PartnerId == partnerId && c.Side == ChargeSide.Revenue && c.StatementId == null && c.Order!.Status != OrderStatus.Requested && c.Order.Status != OrderStatus.Cancelled).SumAsync(c => c.AmountVnd + c.VatVnd, ct);
        return billed + open;
    }
}

internal sealed class OverdueJob(IAppDbFactory dbf, IClock clock, INotificationService notify, IDirectory directory) : IScheduledJob
{
    public string Name => "Nhắc công nợ quá hạn";
    public TimeSpan Interval => TimeSpan.FromHours(6);
    public async Task RunAsync(CancellationToken ct)
    {
        await using var db = dbf.Create();
        var today = clock.Today; var soon = today.AddDays(3);
        foreach (var s in await db.Set<Statement>().AsNoTracking().Where(s => s.Kind == StatementKind.Receivable && (s.Status == StatementStatus.Issued || s.Status == StatementStatus.PartiallyPaid) && s.DueDate <= soon).ToListAsync(ct))
        {
            var over = s.DueDate < today;
            var week = over ? (today.DayNumber - s.DueDate.DayNumber) / 7 : -1;   // quá hạn nhắc mỗi tuần một lần
            await notify.NotifyAsync(await directory.CustomerUsersAsync(s.PartnerId, ct), over ? $"Bảng kê {s.Code} đã quá hạn" : $"Bảng kê {s.Code} sắp đến hạn", $"Còn {s.Total - s.Paid:N0} đ, hạn {s.DueDate:dd/MM/yyyy}.", $"app://statement/{s.Id}", "finance", $"due-{s.Id}-{week}", ct: ct);
        }
    }
}

internal sealed class FinanceDashboard(IAppDbFactory dbf, IClock clock, ICurrentUser me) : IDashboardContributor
{
    public async Task<IEnumerable<DashboardItem>> GetAsync(CancellationToken ct)
    {
        if (!me.HasPermission(Permissions.FinanceView)) return [];
        await using var db = dbf.Create();
        var today = clock.Today;
        var over = await db.Set<Statement>().CountAsync(s => s.Kind == StatementKind.Receivable && s.DueDate < today && (s.Status == StatementStatus.Issued || s.Status == StatementStatus.PartiallyPaid), ct);
        var pend = await db.Set<Payment>().CountAsync(p => p.Status == PaymentStatus.Pending, ct);
        var pay = await db.Set<Statement>().CountAsync(s => s.Kind == StatementKind.Payable && s.DueDate <= today.AddDays(3) && (s.Status == StatementStatus.Issued || s.Status == StatementStatus.PartiallyPaid), ct);
        return [new("finance", "Bảng kê phải thu quá hạn", over, "/finance/receivable?overdue=true", over > 0 ? "error" : "info"), new("finance", "Thanh toán chờ đối soát", pend, "/finance/payments", pend > 0 ? "warning" : "info"),
            new("finance", "Phải trả đến hạn trong 3 ngày", pay, "/finance/payable", pay > 0 ? "warning" : "info")];
    }
}

public static class FinanceModule
{
    public static IServiceCollection AddFinanceModule(this IServiceCollection s)
    {
        s.AddScoped<ChargeService>(); s.AddScoped<StatementService>(); s.AddScoped<ReportService>(); s.AddScoped<StandardReportService>(); s.AddScoped<IReceivableQuery, ReceivableQuery>();
        s.AddScoped<IScheduledJob, OverdueJob>(); s.AddScoped<IDashboardContributor, FinanceDashboard>();
        return s;
    }
}
