using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TransportManager.Modules.Sales;

public sealed record RateRow(Guid Id, RateSide Side, Guid? PartnerId, string? PartnerName, TransportMode Mode, string OriginZone, string DestinationZone, string? EquipmentType, Guid? ChargeCodeId, RateBasis Basis,
    decimal FromQty, decimal Price, decimal MinCharge, string Currency, DateOnly ValidFrom, DateOnly? ValidTo, string? Note);
public sealed record RateMatch(Guid RateId, string Description, Guid? ChargeCodeId, decimal Quantity, string Unit, decimal UnitPrice, string Currency, decimal ExchangeRate, bool IsMinCharge);

public sealed class RateService(IAppDbFactory dbf, ICurrentUser me, IClock clock)
{
    public async Task<PagedResult<RateRow>> ListAsync(RateSide side, TransportMode? mode, string? search, bool currentOnly, int page, int pageSize = 40, CancellationToken ct = default)
    {
        me.Require(Permissions.SalesView);
        var today = clock.Today;
        await using var db = dbf.Create();
        var q = db.Set<RateCard>().AsNoTracking().Where(r => r.Side == side);
        if (mode is { } m) q = q.Where(r => r.Mode == m);
        if (currentOnly) q = q.Where(r => r.ValidFrom <= today && (r.ValidTo == null || r.ValidTo >= today));
        if (!string.IsNullOrWhiteSpace(search)) { var p = $"%{search.Trim()}%"; q = q.Where(r => EF.Functions.ILike(r.OriginZone, p) || EF.Functions.ILike(r.DestinationZone, p) || (r.Partner != null && EF.Functions.ILike(r.Partner.Name, p))); }
        return await q.OrderBy(r => r.Mode).ThenBy(r => r.OriginZone).ThenBy(r => r.DestinationZone).ThenBy(r => r.EquipmentType).ThenBy(r => r.FromQty)
            .Select(r => new RateRow(r.Id, r.Side, r.PartnerId, r.Partner!.Name, r.Mode, r.OriginZone, r.DestinationZone, r.EquipmentType, r.ChargeCodeId, r.Basis, r.FromQty, r.Price, r.MinCharge, r.Currency, r.ValidFrom, r.ValidTo, r.Note))
            .ToPagedAsync(page, pageSize, ct);
    }

    public async Task SaveAsync(RateCard m, CancellationToken ct = default)
    {
        me.Require(Permissions.SalesManage);
        new Guard().NotEmpty(m.OriginZone, "OriginZone", "Vùng đi").NotEmpty(m.DestinationZone, "DestinationZone", "Vùng đến")
            .Require(m.Price > 0, "Price", "Đơn giá phải lớn hơn 0.").Require(m.MinCharge >= 0 && m.FromQty >= 0, "MinCharge", "Mức tối thiểu và bậc không được âm.")
            .Require(m.ValidTo is null || m.ValidTo >= m.ValidFrom, "ValidTo", "Ngày hết hiệu lực phải sau ngày bắt đầu.")
            .Require(System.Text.RegularExpressions.Regex.IsMatch(m.Currency ?? "", "^[A-Za-z]{3}$"), "Currency", "Loại tiền gồm 3 chữ cái.").ThrowIfInvalid();
        await using var db = dbf.Create();
        var e = await db.Set<RateCard>().FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (e is null) { e = new RateCard(); db.Set<RateCard>().Add(e); }
        e.Side = m.Side; e.PartnerId = m.PartnerId; e.Mode = m.Mode; e.OriginZone = m.OriginZone.Trim().ToUpperInvariant(); e.DestinationZone = m.DestinationZone.Trim().ToUpperInvariant(); e.EquipmentType = TextUtil.Trim(m.EquipmentType);
        e.ChargeCodeId = m.ChargeCodeId; e.Basis = m.Basis; e.FromQty = m.FromQty; e.Price = m.Price; e.MinCharge = m.MinCharge; e.Currency = m.Currency!.ToUpperInvariant(); e.ValidFrom = m.ValidFrom; e.ValidTo = m.ValidTo; e.Note = TextUtil.Trim(m.Note);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.SalesManage);
        await using var db = dbf.Create();
        await db.Set<RateCard>().Where(x => x.Id == id).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Tìm giá áp dụng: đúng phương thức, tuyến, còn hiệu lực; ưu tiên giá riêng của đối tác hơn giá chung,
    /// đúng loại xe / container hơn giá không ghi loại, bậc số lượng cao nhất phù hợp. Mỗi loại phí lấy một giá.
    /// </summary>
    public async Task<List<RateMatch>> MatchAsync(RateSide side, Guid? partnerId, TransportMode mode, Guid? originId, Guid? destinationId, decimal grossKg, decimal cbm, int containers, string? equipment, CancellationToken ct = default)
    {
        me.Require(Permissions.SalesView);
        var today = clock.Today;
        await using var db = dbf.Create();
        var zones = await db.Set<Location>().Where(l => l.Id == originId || l.Id == destinationId).ToDictionaryAsync(l => l.Id, l => l.Zone, ct);
        if (originId is not { } a || destinationId is not { } b || !zones.TryGetValue(a, out var from) || !zones.TryGetValue(b, out var to)) return [];
        var rates = await db.Set<RateCard>().AsNoTracking().Where(r => r.Side == side && r.Mode == mode && r.OriginZone == from && r.DestinationZone == to && r.ValidFrom <= today
            && (r.ValidTo == null || r.ValidTo >= today) && (r.PartnerId == null || r.PartnerId == partnerId)).ToListAsync(ct);
        var chargeable = Chargeable.Of(mode, grossKg, cbm, containers);
        var codes = await db.Set<CatalogItem>().Where(c => c.Category == CatalogCategory.ChargeCode).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var result = new List<RateMatch>();
        foreach (var g in rates.GroupBy(r => r.ChargeCodeId))
        {
            var best = g.Where(r => (r.EquipmentType is null || r.EquipmentType == equipment) && r.FromQty <= chargeable)
                .OrderByDescending(r => r.PartnerId != null).ThenByDescending(r => r.EquipmentType != null).ThenByDescending(r => r.FromQty).ThenByDescending(r => r.ValidFrom).FirstOrDefault();
            if (best is null) continue;
            var (qty, price, isMin) = Price(best, mode, grossKg, cbm, containers);
            var fx = await LocationService.RateAsync(db, best.Currency, today, ct);
            var name = best.ChargeCodeId is { } c ? codes.GetValueOrDefault(c, "Cước vận chuyển") : "Cước vận chuyển";
            result.Add(new RateMatch(best.Id, $"{name} {from} → {to}{(best.EquipmentType is null ? "" : $" ({best.EquipmentType})")}{(isMin ? " (mức tối thiểu)" : "")}", best.ChargeCodeId, qty, isMin ? "lô" : SalesText.Basis(best.Basis), price, best.Currency, fx, isMin));
        }
        return result;
    }

    /// <summary>Số lượng × đơn giá theo cơ sở tính; thấp hơn mức tối thiểu thì tính mức tối thiểu.</summary>
    public static (decimal Quantity, decimal UnitPrice, bool IsMin) Price(RateCard r, TransportMode mode, decimal grossKg, decimal cbm, int containers)
    {
        var qty = r.Basis switch
        {
            RateBasis.PerKg => mode == TransportMode.SeaLcl ? grossKg : Chargeable.Of(mode, grossKg, cbm, containers),
            RateBasis.PerCbm => cbm,
            RateBasis.PerRevenueTon => Chargeable.Of(TransportMode.SeaLcl, grossKg, cbm, 0),
            RateBasis.PerContainer => Math.Max(1, containers),
            _ => 1
        };
        return r.MinCharge > 0 && qty * r.Price < r.MinCharge ? (1, r.MinCharge, true) : (qty, r.Price, false);
    }
}

public sealed record QuoteListItem(Guid Id, string Code, string CustomerName, TransportMode Mode, TradeDirection Direction, string? From, string? To, decimal TotalVnd, DateOnly ValidUntil, QuoteStatus Status, DateTime CreatedAt, Guid? OrderId);
public sealed record QuoteDetail(Quotation Quote, string CustomerName, string? OriginName, string? DestinationName, string? OrderCode);

public sealed class QuotationService(IAppDbFactory dbf, ICurrentUser me, IClock clock, INotificationService notify, IDirectory directory, IDataScope scope)
{
    private static IQueryable<QuoteListItem> Rows(IQueryable<Quotation> q) => q.OrderByDescending(x => x.CreatedAt).Select(x => new QuoteListItem(x.Id, x.Code, x.Customer!.Name, x.Mode, x.Direction, x.Origin!.Name, x.Destination!.Name, x.TotalVnd, x.ValidUntil, x.Status, x.CreatedAt, x.OrderId));

    public async Task<PagedResult<QuoteListItem>> ListAsync(string? search, QuoteStatus? status, int page, int pageSize = 30, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var q = db.Set<Quotation>().AsNoTracking();
        if (me.IsCustomer) { var pid = me.RequirePartner(); q = q.Where(x => x.CustomerId == pid && x.Status != QuoteStatus.Draft); }
        else { me.Require(Permissions.SalesView); q = await Scoped(q, ct); }
        if (status is { } s) q = q.Where(x => x.Status == s);
        if (!string.IsNullOrWhiteSpace(search)) { var p = $"%{TextUtil.Normalize(search)}%"; q = q.Where(x => EF.Functions.ILike(x.Code, p) || EF.Functions.ILike(EF.Functions.Unaccent(x.Customer!.Name), p)); }
        return await Rows(q).ToPagedAsync(page, pageSize, ct);
    }

    private async Task<IQueryable<Quotation>> Scoped(IQueryable<Quotation> q, CancellationToken ct) => SalesScope.Quotes(q, (await scope.OwnersAsync(ct)).AsNullable());

    private async Task<Quotation> LoadAsync(IAppDb db, Guid id, bool tracking, CancellationToken ct)
    {
        var q = db.Set<Quotation>().Include(x => x.Lines).Include(x => x.Customer).Include(x => x.Origin).Include(x => x.Destination).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        if (!me.IsCustomer) { me.Require(Permissions.SalesView); q = await Scoped(q, ct); }
        var e = await q.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("báo giá");
        if (me.IsCustomer) { if (e.CustomerId != me.PartnerId || e.Status == QuoteStatus.Draft) throw new NotFoundException("báo giá"); }
        else me.Require(Permissions.SalesView);
        return e;
    }

    public async Task<QuoteDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var e = await LoadAsync(db, id, false, ct);
        e.Lines = e.Lines.OrderBy(l => l.SortOrder).ToList();
        var order = e.OrderId is { } o ? await db.Set<TransportOrder>().Where(x => x.Id == o).Select(x => x.Code).FirstOrDefaultAsync(ct) : null;
        return new QuoteDetail(e, e.Customer!.Name, e.Origin?.Name, e.Destination?.Name, order);
    }

    public async Task<Guid> SaveAsync(Quotation m, CancellationToken ct = default)
    {
        me.Require(Permissions.SalesManage);
        var intl = SalesText.IsInternational(m.Mode);
        new Guard().Require(m.CustomerId != Guid.Empty, "CustomerId", "Chọn khách hàng.").Require(m.OriginId is not null && m.DestinationId is not null, "OriginId", "Chọn nơi đi và nơi đến.")
            .Require(intl == (m.Direction != TradeDirection.Domestic), "Direction", intl ? "Chọn xuất khẩu hoặc nhập khẩu." : "FTL và LTL là vận chuyển trong nước.")
            .Require(m.ValidUntil >= clock.Today, "ValidUntil", "Ngày hiệu lực không được ở quá khứ.").Require(m.Lines.Count > 0, "Lines", "Báo giá cần ít nhất một dòng phí.")
            .Require(m.Lines.All(l => !string.IsNullOrWhiteSpace(l.Description) && l.Quantity > 0 && l.UnitPrice >= 0 && l.VatRate is >= 0 and <= 20), "Lines", "Dòng phí cần diễn giải, số lượng > 0, đơn giá không âm, VAT 0–20%.").ThrowIfInvalid();
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var e = await (await Scoped(db.Set<Quotation>(), ct)).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (e is null && await db.Set<Quotation>().AnyAsync(x => x.Id == m.Id, ct)) throw new ForbiddenException("Báo giá này không thuộc phạm vi bạn phụ trách.");
        if (e is null) { e = new Quotation { Code = await Numbering.NextAsync(db, "BG", clock.Today, ct), SalesUserId = me.UserId }; db.Set<Quotation>().Add(e); }
        else if (e.Status is QuoteStatus.Accepted) throw new AppException("Báo giá đã được khách đồng ý, không sửa được.");
        e.CustomerId = m.CustomerId; e.Mode = m.Mode; e.Direction = m.Direction; e.OriginId = m.OriginId; e.DestinationId = m.DestinationId; e.Incoterm = TextUtil.Trim(m.Incoterm); e.CargoDescription = TextUtil.Trim(m.CargoDescription) ?? "Hàng hoá";
        e.Packages = m.Packages; e.GrossKg = m.GrossKg; e.Cbm = m.Cbm; e.Containers = m.Containers; e.ContainerType = m.ContainerType; e.ValidUntil = m.ValidUntil; e.TransitDays = m.TransitDays; e.Terms = TextUtil.Trim(m.Terms);
        e.ChargeableQty = Chargeable.Of(e.Mode, e.GrossKg, e.Cbm, e.Containers); e.Status = QuoteStatus.Draft; e.RejectReason = null;
        e.Lines.Clear();
        var i = 0;
        foreach (var l in m.Lines)
        {
            var cur = (l.Currency ?? "VND").Trim().ToUpperInvariant();
            e.Lines.Add(new QuotationLine { QuotationId = e.Id, ChargeCodeId = l.ChargeCodeId, Description = l.Description.Trim(), Quantity = l.Quantity, Unit = l.Unit ?? "", UnitPrice = l.UnitPrice, Currency = cur,
                ExchangeRate = cur == "VND" ? 1 : l.ExchangeRate > 1 ? l.ExchangeRate : await LocationService.RateAsync(db, cur, clock.Today, ct), VatRate = l.VatRate, SortOrder = i++ });
        }
        e.TotalVnd = e.Lines.Sum(l => l.AmountVnd + l.VatVnd);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return e.Id;
    }

    public async Task SendAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.SalesManage);
        await using var db = dbf.Create();
        var e = await LoadAsync(db, id, true, ct);
        if (e.Status != QuoteStatus.Draft) throw new AppException("Báo giá đã gửi.");
        if (e.ValidUntil < clock.Today) throw new AppException("Báo giá đã hết hiệu lực, cập nhật ngày trước khi gửi.");
        e.Status = QuoteStatus.Sent;
        await db.SaveChangesAsync(ct);
        await notify.NotifyAsync(await directory.CustomerUsersAsync(e.CustomerId, ct), $"Báo giá {e.Code}", $"{SalesText.Mode(e.Mode)} {e.Origin?.Name} → {e.Destination?.Name}: {e.TotalVnd:N0} đ, hiệu lực đến {e.ValidUntil:dd/MM/yyyy}.", $"app://quote/{e.Id}", "sales", sendEmail: true, ct: ct);
    }

    public async Task RejectAsync(Guid id, string? reason, CancellationToken ct = default)
    {
        if (!me.IsCustomer) me.Require(Permissions.SalesManage);
        await using var db = dbf.Create();
        var e = await LoadAsync(db, id, true, ct);
        if (e.Status != QuoteStatus.Sent) throw new AppException("Báo giá không ở trạng thái chờ khách trả lời.");
        e.Status = QuoteStatus.Rejected; e.RejectReason = TextUtil.Trim(reason);
        await db.SaveChangesAsync(ct);
        if (me.IsCustomer && e.SalesUserId is { } s) await notify.NotifyAsync([s], $"Khách từ chối báo giá {e.Code}", e.RejectReason ?? e.Customer!.Name, $"/quotes/{e.Id}", "sales", ct: ct);
    }

    /// <summary>Khách đồng ý (trên app hoặc nhân viên ghi nhận): tạo đơn hàng kèm doanh thu theo đúng dòng báo giá.</summary>
    public async Task<Guid> AcceptAsync(Guid id, CancellationToken ct = default)
    {
        if (!me.IsCustomer) me.Require(Permissions.SalesManage);
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // khoá dòng để hai người bấm cùng lúc không tạo hai đơn
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM sales.quotations WHERE id = {id} FOR UPDATE", ct);
        var e = await LoadAsync(db, id, true, ct);
        if (e.Status != QuoteStatus.Sent) throw new AppException("Báo giá chưa gửi, đã xử lý hoặc hết hạn.");
        if (e.ValidUntil < clock.Today) throw new AppException("Báo giá đã hết hiệu lực. Vui lòng yêu cầu báo giá mới.");
        var o = new TransportOrder
        {
            CustomerId = e.CustomerId, Code = await Numbering.NextAsync(db, "DH", clock.Today, ct), TrackingCode = OrderService.NewTracking(), Mode = e.Mode, Direction = e.Direction, Status = OrderStatus.Requested,
            OriginId = e.OriginId, PickupAddress = e.Origin?.Address ?? e.Origin?.Name ?? "", PickupContact = e.Origin?.ContactName, PickupPhone = e.Origin?.Phone,
            DestinationId = e.DestinationId, DeliveryAddress = e.Destination?.Address ?? e.Destination?.Name ?? "", ConsigneeName = e.Destination?.ContactName, ConsigneePhone = e.Destination?.Phone,
            Incoterm = e.Incoterm, CargoDescription = e.CargoDescription, Packages = e.Packages, GrossKg = e.GrossKg, Cbm = e.Cbm, Containers = e.Containers, ContainerType = e.ContainerType, ChargeableQty = e.ChargeableQty,
            QuotationId = e.Id, SalesUserId = e.SalesUserId, FromCustomerApp = me.IsCustomer
        };
        db.Set<TransportOrder>().Add(o);
        OrderFlow.Add(db, o.Id, MilestoneCode.Created, clock.UtcNow, note: $"Từ báo giá {e.Code}");
        foreach (var l in e.Lines.OrderBy(l => l.SortOrder))
        {
            var c = new Charge { Side = ChargeSide.Revenue, OrderId = o.Id, PartnerId = e.CustomerId, ChargeCodeId = l.ChargeCodeId, Description = l.Description, Date = clock.Today, Quantity = l.Quantity, UnitPrice = l.UnitPrice, Currency = l.Currency, ExchangeRate = l.ExchangeRate, VatRate = l.VatRate };
            c.Recalculate();
            db.Set<Charge>().Add(c);
        }
        e.Status = QuoteStatus.Accepted; e.OrderId = o.Id;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (me.IsCustomer) await notify.NotifyAsync(await directory.StaffWithPermissionAsync(Permissions.OrderManage, ct), $"Khách đồng ý báo giá {e.Code}", $"Đã tạo đơn {o.Code}, chờ xác nhận.", $"/orders/{o.Id}", "sales", ct: ct);
        return o.Id;
    }
}

internal sealed class ExpireQuotesJob(IAppDbFactory dbf, IClock clock) : IScheduledJob
{
    public string Name => "Hết hạn báo giá";
    public TimeSpan Interval => TimeSpan.FromHours(1);
    public async Task RunAsync(CancellationToken ct)
    {
        var today = clock.Today;
        await using var db = dbf.Create();
        await db.Set<Quotation>().Where(q => q.Status == QuoteStatus.Sent && q.ValidUntil < today).ExecuteUpdateAsync(s => s.SetProperty(q => q.Status, QuoteStatus.Expired), ct);
    }
}

/// <summary>File của đơn: nhân viên có quyền xem đơn; khách xem đơn của mình (trừ file phân loại "internal").</summary>
internal sealed class OrderAttachmentPolicy(IAppDbFactory dbf) : IAttachmentAccessPolicy
{
    public string OwnerType => EntityTypes.Order;
    public async Task<bool> CanViewAsync(Guid ownerId, ICurrentUser user, CancellationToken ct)
    {
        if (!user.IsCustomer) return user.HasPermission(Permissions.OrderView);
        await using var db = dbf.Create();
        return await db.Set<TransportOrder>().AnyAsync(o => o.Id == ownerId && o.CustomerId == user.PartnerId, ct);
    }
    public async Task<bool> CanEditAsync(Guid ownerId, ICurrentUser user, CancellationToken ct) =>
        user.IsCustomer ? await CanViewAsync(ownerId, user, ct) : user.HasPermission(Permissions.OrderManage) || user.HasPermission(Permissions.ForwardingManage);
}

internal sealed class SalesDashboard(IAppDbFactory dbf, IClock clock, ICurrentUser me, IDataScope scope) : IDashboardContributor
{
    public async Task<IEnumerable<DashboardItem>> GetAsync(CancellationToken ct)
    {
        var list = new List<DashboardItem>();
        var now = clock.UtcNow; var soon = clock.Today.AddDays(3);
        await using var db = dbf.Create();
        var owners = (await scope.OwnersAsync(ct)).AsNullable();
        var orders = SalesScope.Orders(db.Set<TransportOrder>(), owners);
        if (me.HasPermission(Permissions.OrderView))
        {
            var req = await orders.CountAsync(o => o.Status == OrderStatus.Requested, ct);
            var late = await orders.CountAsync(o => o.Status < OrderStatus.Delivered && o.DeliveryDue < now, ct);
            list.Add(new("sales", "Đơn chờ xác nhận", req, "/orders?status=Requested", req > 0 ? "warning" : "info"));
            list.Add(new("sales", "Đơn trễ hẹn giao", late, "/orders?late=true", late > 0 ? "error" : "info"));
        }
        if (me.HasPermission(Permissions.SalesView))
        {
            var q = await SalesScope.Quotes(db.Set<Quotation>(), owners).CountAsync(x => x.Status == QuoteStatus.Sent && x.ValidUntil <= soon, ct);
            list.Add(new("sales", "Báo giá sắp hết hạn", q, "/quotes?status=Sent", q > 0 ? "warning" : "info"));
        }
        return list;
    }
}

public static class SalesModule
{
    public static IServiceCollection AddSalesModule(this IServiceCollection s)
    {
        s.AddScoped<OrderService>(); s.AddScoped<RateService>(); s.AddScoped<QuotationService>();
        s.AddScoped<IScheduledJob, ExpireQuotesJob>(); s.AddScoped<IAttachmentAccessPolicy, OrderAttachmentPolicy>(); s.AddScoped<IDashboardContributor, SalesDashboard>();
        return s;
    }
}
