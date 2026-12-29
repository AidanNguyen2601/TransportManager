using System.Security.Cryptography;
using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Sales;

public static class SalesText
{
    public static string Mode(TransportMode m) => m switch
    {
        TransportMode.Ftl => "Nguyên chuyến (FTL)", TransportMode.Ltl => "Hàng ghép (LTL)", TransportMode.SeaFcl => "Biển FCL", TransportMode.SeaLcl => "Biển LCL",
        TransportMode.Air => "Hàng không", TransportMode.CrossBorder => "Bộ qua biên giới", _ => "Phát nhanh quốc tế"
    };
    public static string Direction(TradeDirection d) => d switch { TradeDirection.Domestic => "Trong nước", TradeDirection.Export => "Xuất khẩu", _ => "Nhập khẩu" };
    public static string Status(OrderStatus s) => s switch
    {
        OrderStatus.Requested => "Chờ xác nhận", OrderStatus.Confirmed => "Đã xác nhận", OrderStatus.Planned => "Đã xếp lịch", OrderStatus.InTransit => "Đang vận chuyển",
        OrderStatus.Delivered => "Đã giao", OrderStatus.Completed => "Hoàn tất", _ => "Đã huỷ"
    };
    public static string Quote(QuoteStatus s) => s switch { QuoteStatus.Draft => "Nháp", QuoteStatus.Sent => "Đã gửi", QuoteStatus.Accepted => "Khách đồng ý", QuoteStatus.Rejected => "Khách từ chối", _ => "Hết hạn" };
    public static string Basis(RateBasis b) => b switch
    {
        RateBasis.PerTrip => "chuyến", RateBasis.PerKg => "kg", RateBasis.PerCbm => "m³", RateBasis.PerContainer => "container", RateBasis.PerRevenueTon => "tấn cước (RT)", _ => "lô"
    };
    public static string Milestone(MilestoneCode c) => c switch
    {
        MilestoneCode.Created => "Tạo đơn", MilestoneCode.Confirmed => "Xác nhận đơn", MilestoneCode.VehicleAssigned => "Đã xếp xe", MilestoneCode.PickedUp => "Đã lấy hàng",
        MilestoneCode.AtWarehouse => "Đến kho / cảng xuất", MilestoneCode.CustomsDeclared => "Đã mở tờ khai", MilestoneCode.CustomsCleared => "Đã thông quan", MilestoneCode.Departed => "Đã khởi hành",
        MilestoneCode.Transshipment => "Chuyển tải", MilestoneCode.Arrived => "Đã đến nơi", MilestoneCode.OutForDelivery => "Đang giao", MilestoneCode.Delivered => "Giao thành công",
        MilestoneCode.Exception => "Sự cố", MilestoneCode.Cancelled => "Huỷ đơn", MilestoneCode.Completed => "Hoàn tất", _ => "Ghi chú"
    };
    public static bool IsInternational(TransportMode m) => m >= TransportMode.SeaFcl;
    public static readonly string[] Incoterms = ["EXW", "FCA", "FAS", "FOB", "CFR", "CIF", "CPT", "CIP", "DAP", "DPU", "DDP"];
    public static readonly string[] ContainerTypes = ["20GP", "40GP", "40HC", "45HC", "20RF", "40RF", "20OT", "40OT", "20FR", "40FR"];
}

/// <summary>Ghi mốc vận chuyển và đổi trạng thái đơn — các phân hệ Đội xe, Quốc tế dùng chung.</summary>
public static class OrderFlow
{
    public static OrderMilestone Add(IAppDb db, Guid orderId, MilestoneCode code, DateTime at, string? place = null, string? note = null, bool isPublic = true)
    {
        var m = new OrderMilestone { OrderId = orderId, Code = code, At = at, Place = place, Note = note, IsPublic = isPublic };
        db.Set<OrderMilestone>().Add(m);
        return m;
    }

    /// <summary>Chỉ cho đi tới (không kéo đơn đã giao về đang chạy).</summary>
    public static void Advance(TransportOrder o, OrderStatus to)
    {
        if (o.Status is OrderStatus.Cancelled or OrderStatus.Completed) return;
        if (to > o.Status) o.Status = to;
    }
}

public sealed record OrderListItem(Guid Id, string Code, string CustomerName, TransportMode Mode, TradeDirection Direction, OrderStatus Status, string From, string To,
    int Packages, decimal GrossKg, decimal Cbm, DateTime? PickupAt, DateTime? DeliveryDue, DateTime? DeliveredAt, DateTime CreatedAt, bool Late, bool FromCustomerApp);
public sealed record MilestoneView(Guid Id, MilestoneCode Code, string Name, DateTime At, string? Place, string? Note, bool IsPublic);
public sealed record OrderDetail(TransportOrder Order, string CustomerName, string? OriginName, string? DestinationName, string? SalesName, string? QuotationCode, List<MilestoneView> Milestones, bool Late);
public sealed record TrackingView(string Code, string Mode, string Status, string From, string To, DateTime? DeliveryDue, DateTime? DeliveredAt, List<MilestoneView> Milestones);
public sealed record CargoInput(string Description, string? PackageType, int Packages, decimal LengthCm, decimal WidthCm, decimal HeightCm, decimal GrossKg);

public sealed class OrderEdit
{
    public Guid? Id { get; set; }
    public Guid CustomerId { get; set; }
    public string? CustomerRef { get; set; }
    public TransportMode Mode { get; set; }
    public TradeDirection Direction { get; set; }
    public Guid? OriginId { get; set; }
    public string? PickupAddress { get; set; }
    public string? PickupContact { get; set; }
    public string? PickupPhone { get; set; }
    public DateTime? PickupAt { get; set; }               // UTC
    public Guid? DestinationId { get; set; }
    public string? DeliveryAddress { get; set; }
    public string? ConsigneeName { get; set; }
    public string? ConsigneePhone { get; set; }
    public DateTime? DeliveryDue { get; set; }            // UTC
    public string? Incoterm { get; set; }
    public Guid? CargoTypeId { get; set; }
    public string? CargoDescription { get; set; }
    public string? HsCode { get; set; }
    public int Packages { get; set; }
    public decimal GrossKg { get; set; }
    public decimal Cbm { get; set; }
    public int Containers { get; set; }
    public string? ContainerType { get; set; }
    public decimal CargoValue { get; set; }
    public bool IsDangerous { get; set; }
    public string? UnNumber { get; set; }
    public string? Temperature { get; set; }
    public Guid? SalesUserId { get; set; }
    public string? Note { get; set; }
    /// <summary>Có dòng kiện thì tổng kiện, kg, m³ tính từ các dòng.</summary>
    public List<CargoInput> Lines { get; set; } = [];
}

public sealed class OrderService(IAppDbFactory dbf, ICurrentUser me, IClock clock, INotificationService notify, IDirectory directory, IReceivableQuery receivables, IDataScope scope)
{
    private static string From(TransportOrder o) => o.Origin?.Name ?? o.PickupAddress;

    public async Task<PagedResult<OrderListItem>> ListAsync(string? search, OrderStatus? status, bool openOnly, TransportMode? mode, bool? international, Guid? customerId, bool lateOnly,
        int page, int pageSize = 30, CancellationToken ct = default)
    {
        me.Require(Permissions.OrderView);
        await using var db = dbf.Create();
        var q = await Scoped(db.Set<TransportOrder>().AsNoTracking(), ct);
        if (status is { } s) q = q.Where(o => o.Status == s);
        if (openOnly) q = q.Where(o => o.Status < OrderStatus.Delivered);
        if (mode is { } m) q = q.Where(o => o.Mode == m);
        if (international is { } i) q = i ? q.Where(o => o.Mode >= TransportMode.SeaFcl) : q.Where(o => o.Mode < TransportMode.SeaFcl);
        if (customerId is { } c) q = q.Where(o => o.CustomerId == c);
        return await Page(q, search, lateOnly, page, pageSize, ct);
    }

    private async Task<PagedResult<OrderListItem>> Page(IQueryable<TransportOrder> q, string? search, bool lateOnly, int page, int pageSize, CancellationToken ct)
    {
        var now = clock.UtcNow;
        if (lateOnly) q = q.Where(o => o.DeliveryDue < now && o.Status < OrderStatus.Delivered);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var p = $"%{TextUtil.Normalize(search)}%";
            q = q.Where(o => EF.Functions.ILike(o.Code, p) || EF.Functions.ILike(o.TrackingCode, p) || EF.Functions.ILike(EF.Functions.Unaccent(o.Customer!.Name), p)
                             || (o.CustomerRef != null && EF.Functions.ILike(o.CustomerRef, p)) || EF.Functions.ILike(EF.Functions.Unaccent(o.CargoDescription), p));
        }
        return await q.OrderByDescending(o => o.CreatedAt).Select(o => new OrderListItem(o.Id, o.Code, o.Customer!.Name, o.Mode, o.Direction, o.Status,
            o.Origin != null ? o.Origin.Name : o.PickupAddress, o.Destination != null ? o.Destination.Name : o.DeliveryAddress, o.Packages, o.GrossKg, o.Cbm, o.PickupAt, o.DeliveryDue,
            o.DeliveredAt, o.CreatedAt, o.DeliveryDue < now && o.Status < OrderStatus.Delivered, o.FromCustomerApp)).ToPagedAsync(page, pageSize, ct);
    }

    /// <summary>Đơn theo id có kiểm tra quyền: nhân viên cần quyền xem đơn, khách chỉ đơn của công ty mình.</summary>
    /// <summary>Lọc theo phạm vi dữ liệu của nhân viên (khách hàng dùng app đã lọc theo công ty).</summary>
    private async Task<IQueryable<TransportOrder>> Scoped(IQueryable<TransportOrder> q, CancellationToken ct) => SalesScope.Orders(q, (await scope.OwnersAsync(ct)).AsNullable());

    private async Task<TransportOrder> AccessibleAsync(IAppDb db, Guid id, bool tracking, CancellationToken ct)
    {
        var q = db.Set<TransportOrder>().Include(o => o.Customer).Include(o => o.Origin).Include(o => o.Destination).Include(o => o.Lines).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        if (!me.IsCustomer) { me.Require(Permissions.OrderView); q = await Scoped(q, ct); }
        var o = await q.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("đơn hàng");
        if (me.IsCustomer) { if (o.CustomerId != me.PartnerId) throw new NotFoundException("đơn hàng"); }
        else me.Require(Permissions.OrderView);
        return o;
    }

    public async Task<OrderDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var o = await AccessibleAsync(db, id, false, ct);
        var ms = await Milestones(db, id, me.IsCustomer, ct);
        var sales = o.SalesUserId is { } u ? (await directory.NamesAsync([u], ct)).GetValueOrDefault(u) : null;
        var quote = o.QuotationId is { } qid ? await db.Set<Quotation>().Where(x => x.Id == qid).Select(x => x.Code).FirstOrDefaultAsync(ct) : null;
        return new OrderDetail(o, o.Customer!.Name, o.Origin?.Name, o.Destination?.Name, sales, quote, ms, o.DeliveryDue < clock.UtcNow && o.Status < OrderStatus.Delivered);
    }

    private static async Task<List<MilestoneView>> Milestones(IAppDb db, Guid orderId, bool publicOnly, CancellationToken ct)
    {
        var raw = await db.Set<OrderMilestone>().AsNoTracking().Where(m => m.OrderId == orderId && (!publicOnly || m.IsPublic)).OrderByDescending(m => m.At).ThenByDescending(m => m.CreatedAt).ToListAsync(ct);
        return raw.Select(m => new MilestoneView(m.Id, m.Code, SalesText.Milestone(m.Code), m.At, m.Place, m.Note, m.IsPublic)).ToList();
    }

    private static void Validate(OrderEdit m)
    {
        var intl = SalesText.IsInternational(m.Mode);
        new Guard()
            .Require(m.CustomerId != Guid.Empty, "CustomerId", "Chọn khách hàng.")
            .Require(intl == (m.Direction != TradeDirection.Domestic), "Direction", intl ? "Phương thức quốc tế cần chọn xuất khẩu hoặc nhập khẩu." : "FTL và LTL là vận chuyển trong nước.")
            .Require(m.OriginId is not null || !string.IsNullOrWhiteSpace(m.PickupAddress), "PickupAddress", "Nhập nơi lấy hàng.")
            .Require(m.DestinationId is not null || !string.IsNullOrWhiteSpace(m.DeliveryAddress), "DeliveryAddress", "Nhập nơi giao hàng.")
            .NotEmpty(m.CargoDescription, "CargoDescription", "Tên hàng")
            .Require(m.Lines.All(l => l.Packages > 0 && l.LengthCm >= 0 && l.WidthCm >= 0 && l.HeightCm >= 0 && l.GrossKg >= 0), "Lines", "Số kiện phải lớn hơn 0, kích thước và cân nặng không âm.")
            .Require(m.Lines.Count > 0 || (m.Packages >= 0 && m.GrossKg >= 0 && m.Cbm >= 0), "GrossKg", "Khối lượng không được âm.")
            .Require(m.Mode is TransportMode.Ftl or TransportMode.SeaFcl || m.Lines.Sum(l => l.GrossKg) + m.GrossKg > 0, "GrossKg", "Nhập khối lượng hàng.")
            .Require(m.Mode != TransportMode.SeaFcl || m.Containers > 0, "Containers", "Hàng FCL cần số container.")
            .Require(m.PickupAt is null || m.DeliveryDue is null || m.DeliveryDue > m.PickupAt, "DeliveryDue", "Hẹn giao phải sau giờ lấy hàng.")
            .Require(!m.IsDangerous || !string.IsNullOrWhiteSpace(m.UnNumber), "UnNumber", "Hàng nguy hiểm cần số UN.")
            .Require(string.IsNullOrEmpty(m.Incoterm) || SalesText.Incoterms.Contains(m.Incoterm), "Incoterm", "Incoterm không hợp lệ.")
            .ThrowIfInvalid();
    }

    private static async Task ApplyAsync(IAppDb db, TransportOrder o, OrderEdit m, CancellationToken ct)
    {
        var locs = await db.Set<Location>().Where(l => l.Id == m.OriginId || l.Id == m.DestinationId).ToDictionaryAsync(l => l.Id, ct);
        var from = m.OriginId is { } a ? locs.GetValueOrDefault(a) ?? throw new ValidationException("Nơi lấy hàng không hợp lệ.") : null;
        var to = m.DestinationId is { } b ? locs.GetValueOrDefault(b) ?? throw new ValidationException("Nơi giao hàng không hợp lệ.") : null;
        o.CustomerRef = TextUtil.Trim(m.CustomerRef); o.Mode = m.Mode; o.Direction = m.Direction;
        o.OriginId = m.OriginId; o.PickupAddress = TextUtil.Trim(m.PickupAddress) ?? from?.Address ?? from?.Name ?? ""; o.PickupContact = TextUtil.Trim(m.PickupContact) ?? from?.ContactName; o.PickupPhone = TextUtil.Phone(m.PickupPhone) ?? from?.Phone;
        o.DestinationId = m.DestinationId; o.DeliveryAddress = TextUtil.Trim(m.DeliveryAddress) ?? to?.Address ?? to?.Name ?? ""; o.ConsigneeName = TextUtil.Trim(m.ConsigneeName) ?? to?.ContactName; o.ConsigneePhone = TextUtil.Trim(m.ConsigneePhone) ?? to?.Phone;
        o.PickupAt = m.PickupAt; o.DeliveryDue = m.DeliveryDue; o.Incoterm = TextUtil.Trim(m.Incoterm); o.CargoTypeId = m.CargoTypeId; o.CargoDescription = m.CargoDescription!.Trim(); o.HsCode = TextUtil.Trim(m.HsCode);
        o.Containers = m.Mode == TransportMode.SeaFcl ? m.Containers : 0; o.ContainerType = m.Mode == TransportMode.SeaFcl ? m.ContainerType ?? "40HC" : null;
        o.CargoValue = m.CargoValue; o.IsDangerous = m.IsDangerous; o.UnNumber = m.IsDangerous ? TextUtil.Trim(m.UnNumber) : null; o.Temperature = TextUtil.Trim(m.Temperature); o.Note = TextUtil.Trim(m.Note);
        o.Lines.Clear();
        foreach (var l in m.Lines)
            o.Lines.Add(new CargoLine { OrderId = o.Id, Description = string.IsNullOrWhiteSpace(l.Description) ? o.CargoDescription : l.Description.Trim(), PackageType = TextUtil.Trim(l.PackageType), Packages = l.Packages, LengthCm = l.LengthCm, WidthCm = l.WidthCm, HeightCm = l.HeightCm, GrossKg = l.GrossKg });
        if (o.Lines.Count > 0) { o.Packages = o.Lines.Sum(l => l.Packages); o.GrossKg = o.Lines.Sum(l => l.GrossKg); o.Cbm = o.Lines.Sum(l => l.Cbm); }
        else { o.Packages = m.Packages; o.GrossKg = m.GrossKg; o.Cbm = m.Cbm; }
        o.ChargeableQty = Chargeable.Of(o.Mode, o.GrossKg, o.Cbm, o.Containers);
    }

    internal static string NewTracking()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return "VC" + string.Create(10, 0, (s, _) => { for (var i = 0; i < s.Length; i++) s[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)]; });
    }

    /// <summary>Tạo hoặc sửa đơn. Khách hàng tạo từ app thì đơn ở trạng thái chờ xác nhận.</summary>
    public async Task<Guid> SaveAsync(OrderEdit m, CancellationToken ct = default)
    {
        if (me.IsCustomer) { m.CustomerId = me.RequirePartner(); if (m.Id is not null) throw new ForbiddenException("Đơn đã gửi, vui lòng liên hệ để thay đổi."); }
        else me.Require(Permissions.OrderManage);
        Validate(m);
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        TransportOrder o;
        if (m.Id is { } id)
        {
            o = await (await Scoped(db.Set<TransportOrder>(), ct)).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("đơn hàng");
            if (o.Status >= OrderStatus.InTransit) throw new AppException("Đơn đang vận chuyển hoặc đã xong, không sửa được thông tin hàng.");
            if (o.Status == OrderStatus.Planned && (o.Mode != m.Mode || o.OriginId != m.OriginId || o.DestinationId != m.DestinationId)) throw new AppException("Đơn đã xếp chuyến / lô. Gỡ khỏi chuyến trước khi đổi tuyến hoặc phương thức.");
        }
        else
        {
            if (!await db.Set<Partner>().AnyAsync(p => p.Id == m.CustomerId && p.IsCustomer && p.IsActive, ct)) throw new ValidationException("Khách hàng không hợp lệ hoặc đã ngừng giao dịch.");
            o = new TransportOrder { CustomerId = m.CustomerId, Code = await Numbering.NextAsync(db, "DH", clock.Today, ct), TrackingCode = NewTracking(), FromCustomerApp = me.IsCustomer, Status = OrderStatus.Requested };
            db.Set<TransportOrder>().Add(o);
            OrderFlow.Add(db, o.Id, MilestoneCode.Created, clock.UtcNow, note: me.IsCustomer ? "Khách hàng gửi yêu cầu từ app" : null);
        }
        if (!me.IsCustomer) o.SalesUserId = m.SalesUserId ?? o.SalesUserId ?? me.UserId;
        await ApplyAsync(db, o, m, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (me.IsCustomer)
            await notify.NotifyAsync(await directory.StaffWithPermissionAsync(Permissions.OrderManage, ct), $"Yêu cầu vận chuyển mới {o.Code}", $"{me.FullName}: {o.CargoDescription}, {SalesText.Mode(o.Mode)}.", $"/orders/{o.Id}", "sales", ct: ct);
        return o.Id;
    }

    /// <summary>Xác nhận đơn. Vượt hạn mức công nợ thì chỉ người có quyền tài chính được bỏ qua.</summary>
    public async Task ConfirmAsync(Guid id, bool overrideCredit = false, CancellationToken ct = default)
    {
        me.Require(Permissions.OrderManage);
        await using var db = dbf.Create();
        var o = await (await Scoped(db.Set<TransportOrder>(), ct)).Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("đơn hàng");
        if (o.Status != OrderStatus.Requested) throw new AppException("Đơn đã được xác nhận hoặc đã huỷ.");
        if (o.Customer!.CreditLimit > 0)
        {
            var debt = await receivables.OutstandingAsync(o.CustomerId, ct);
            if (debt > o.Customer.CreditLimit && !(overrideCredit && me.HasPermission(Permissions.FinanceManage)))
                throw new AppException($"{o.Customer.Name} đang nợ {debt:N0} đ, vượt hạn mức {o.Customer.CreditLimit:N0} đ. Cần người có quyền tài chính xác nhận.");
        }
        o.Status = OrderStatus.Confirmed;
        OrderFlow.Add(db, o.Id, MilestoneCode.Confirmed, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await notify.NotifyAsync(await directory.CustomerUsersAsync(o.CustomerId, ct), $"Đơn {o.Code} đã được xác nhận", $"{o.CargoDescription}. Theo dõi tiến độ trong app.", $"app://order/{o.Id}", "sales", ct: ct);
        await notify.NotifyAsync(await directory.StaffWithPermissionAsync(SalesText.IsInternational(o.Mode) ? Permissions.ForwardingManage : Permissions.DispatchManage, ct),
            $"Đơn {o.Code} chờ xếp {(SalesText.IsInternational(o.Mode) ? "lô quốc tế" : "chuyến")}", $"{o.Customer.Name}: {o.CargoDescription}", $"/orders/{o.Id}", "sales", ct: ct);
    }

    public async Task CancelAsync(Guid id, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ValidationException("Nhập lý do huỷ.");
        await using var db = dbf.Create();
        var o = await AccessibleAsync(db, id, true, ct);
        if (me.IsCustomer) { if (o.Status != OrderStatus.Requested) throw new AppException("Đơn đã xác nhận, vui lòng liên hệ để huỷ."); }
        else me.Require(Permissions.OrderCancel);
        if (o.Status >= OrderStatus.Planned) throw new AppException("Đơn đã xếp chuyến / lô hoặc đã chạy. Gỡ khỏi chuyến trước khi huỷ.");
        if (await db.Set<Charge>().AnyAsync(c => c.OrderId == id && c.StatementId != null, ct)) throw new AppException("Đơn đã lên bảng kê công nợ, không huỷ được.");
        await db.Set<Charge>().Where(c => c.OrderId == id).ExecuteDeleteAsync(ct);
        o.Status = OrderStatus.Cancelled; o.CancelReason = reason.Trim();
        OrderFlow.Add(db, o.Id, MilestoneCode.Cancelled, clock.UtcNow, note: o.CancelReason);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Ghi mốc thủ công (đơn quốc tế, sự cố, ghi chú).</summary>
    public async Task AddMilestoneAsync(Guid id, MilestoneCode code, DateTime atUtc, string? place, string? note, bool isPublic, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.OrderManage, Permissions.ForwardingManage, Permissions.DispatchManage);
        if (atUtc > clock.UtcNow.AddMinutes(10)) throw new ValidationException("Thời điểm mốc không được ở tương lai.");
        if (code is MilestoneCode.Created or MilestoneCode.Confirmed or MilestoneCode.Cancelled or MilestoneCode.Completed) throw new ValidationException("Mốc này do hệ thống tự ghi.");
        if (code is MilestoneCode.Exception or MilestoneCode.Note && string.IsNullOrWhiteSpace(note)) throw new ValidationException("Nhập nội dung.");
        await using var db = dbf.Create();
        var o = await AccessibleAsync(db, id, true, ct);
        if (o.Status is OrderStatus.Requested or OrderStatus.Cancelled or OrderStatus.Completed) throw new AppException("Đơn chưa xác nhận hoặc đã đóng.");
        OrderFlow.Add(db, id, code, atUtc, TextUtil.Trim(place), TextUtil.Trim(note), isPublic);
        if (code is MilestoneCode.PickedUp or MilestoneCode.Departed or MilestoneCode.Arrived or MilestoneCode.OutForDelivery or MilestoneCode.Transshipment) OrderFlow.Advance(o, OrderStatus.InTransit);
        if (code == MilestoneCode.Delivered) { OrderFlow.Advance(o, OrderStatus.Delivered); o.DeliveredAt ??= atUtc; }
        await db.SaveChangesAsync(ct);
        if (isPublic) await notify.NotifyAsync(await directory.CustomerUsersAsync(o.CustomerId, ct), $"{o.Code}: {SalesText.Milestone(code)}", string.Join(" · ", new[] { place, note }.Where(x => !string.IsNullOrWhiteSpace(x)).DefaultIfEmpty(o.CargoDescription)), $"app://order/{o.Id}", "sales", ct: ct);
    }

    /// <summary>Đóng đơn đã giao khi hồ sơ, chi phí đã đủ.</summary>
    public async Task CompleteAsync(Guid id, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.OrderManage, Permissions.FinanceManage);
        await using var db = dbf.Create();
        var o = await AccessibleAsync(db, id, true, ct);
        if (o.Status != OrderStatus.Delivered) throw new AppException("Chỉ hoàn tất đơn đã giao.");
        if (!await db.Set<Charge>().AnyAsync(c => c.OrderId == id && c.Side == ChargeSide.Revenue, ct)) throw new AppException("Đơn chưa có doanh thu. Ghi cước trước khi hoàn tất.");
        o.Status = OrderStatus.Completed;
        OrderFlow.Add(db, o.Id, MilestoneCode.Completed, clock.UtcNow, isPublic: false);
        await db.SaveChangesAsync(ct);
    }

    // ---------------- Khách hàng & tra cứu công khai ----------------
    public async Task<PagedResult<OrderListItem>> MyOrdersAsync(string? search, bool openOnly, int page, int pageSize = 30, CancellationToken ct = default)
    {
        var pid = me.RequirePartner();
        await using var db = dbf.Create();
        var q = db.Set<TransportOrder>().AsNoTracking().Where(o => o.CustomerId == pid);
        if (openOnly) q = q.Where(o => o.Status < OrderStatus.Delivered);
        return await Page(q, search, false, page, pageSize, ct);
    }

    /// <summary>Tra cứu công khai bằng mã tra cứu: chỉ hành trình, không có tên khách, giá trị hàng hay cước.</summary>
    public async Task<TrackingView?> TrackAsync(string? code, CancellationToken ct = default)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        if (c.Length != 12) return null;
        await using var db = dbf.Create();
        var o = await db.Set<TransportOrder>().AsNoTracking().Include(x => x.Origin).Include(x => x.Destination).FirstOrDefaultAsync(x => x.TrackingCode == c, ct);
        if (o is null) return null;
        var ms = await Milestones(db, o.Id, true, ct);
        return new TrackingView(o.Code, SalesText.Mode(o.Mode), SalesText.Status(o.Status), o.Origin?.Name ?? "Nơi gửi", o.Destination?.Name ?? "Nơi nhận", o.DeliveryDue, o.DeliveredAt,
            ms.Select(m => m.Code is MilestoneCode.Exception or MilestoneCode.Note or MilestoneCode.Cancelled ? m with { Note = null } : m).ToList());
    }
}
