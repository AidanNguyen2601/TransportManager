using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TransportManager.Modules.Forwarding;

public sealed record ShipmentListItem(Guid Id, string Code, TransportMode Mode, TradeDirection Direction, ShipmentStatus Status, string? CarrierName, string? MasterNo, string? BookingNo, string? VesselFlight, string? Voyage,
    string? From, string? To, DateTime? Etd, DateTime? Eta, DateTime? Atd, DateTime? Ata, int Orders, int Containers, int MissingDocs);
public sealed record ShipmentOrderView(Guid OrderId, string OrderCode, string CustomerName, string Cargo, int Packages, decimal GrossKg, decimal Cbm, decimal ChargeableQty, OrderStatus Status, string? HouseNo, FreightTerm Freight);
public sealed record ContainerView(ShipContainer C, DateOnly? DemDeadline, DateOnly? DetDeadline, int DemOver, int DetOver);
public sealed record DocumentView(ShipmentDocument D, int Files);
public sealed record CustomsView(CustomsDeclaration D, string OrderCode);
public sealed record ShipmentDetail(Shipment S, string? CarrierName, string? AgentName, string? From, string? To, List<ShipmentOrderView> Orders, List<ContainerView> Containers, List<DocumentView> Documents, List<CustomsView> Customs);
public sealed record ShipCandidate(Guid OrderId, string Code, string CustomerName, TransportMode Mode, TradeDirection Direction, string From, string To, decimal GrossKg, decimal Cbm, int Containers, string? ContainerType, DateTime? DeliveryDue);
public sealed record CustomerDocument(Guid Id, string Name, string? DocNo, Guid AttachmentId, string FileName);
public sealed record CustomerShipment(string Code, string? MasterNo, string? HouseNo, string? VesselFlight, string? Voyage, string? From, string? To, DateTime? Etd, DateTime? Eta, DateTime? Atd, DateTime? Ata, List<string> Containers, List<CustomerDocument> Documents);

public sealed class ShipmentService(IAppDbFactory dbf, ICurrentUser me, IClock clock, INotificationService notify, IDirectory directory)
{
    public static string StatusName(ShipmentStatus s) => s switch { ShipmentStatus.Booked => "Đã đặt chỗ", ShipmentStatus.Departed => "Đang chạy", ShipmentStatus.Arrived => "Đã đến", ShipmentStatus.Closed => "Đã đóng", _ => "Đã huỷ" };
    public static string ChannelName(CustomsChannel c) => c switch { CustomsChannel.Green => "Luồng xanh", CustomsChannel.Yellow => "Luồng vàng", CustomsChannel.Red => "Luồng đỏ", _ => "Chờ phân luồng" };
    public static string DocStatusName(DocStatus s) => s switch { DocStatus.Received => "Đã nhận", DocStatus.Approved => "Đã duyệt", _ => "Chưa có" };
    public static string MasterLabel(TransportMode m) => m switch { TransportMode.SeaFcl or TransportMode.SeaLcl => "Số MBL", TransportMode.Air => "Số MAWB", TransportMode.Express => "Mã vận đơn hãng", _ => "Số vận đơn đường bộ" };
    public static string HouseLabel(TransportMode m) => m == TransportMode.Air ? "HAWB" : "HBL";

    /// <summary>Bộ chứng từ mặc định theo phương thức và chiều hàng.</summary>
    public static List<(string Name, bool Required)> Checklist(TransportMode mode, TradeDirection dir)
    {
        var l = new List<(string, bool)> { ("Hoá đơn thương mại (Invoice)", true), ("Phiếu đóng gói (Packing list)", true) };
        if (mode != TransportMode.Express) l.Add(("Hợp đồng mua bán", false));
        switch (mode)
        {
            case TransportMode.SeaFcl: case TransportMode.SeaLcl:
                l.Add(("Booking confirmation", true)); l.Add(("Vận đơn (Bill of lading)", true));
                if (dir == TradeDirection.Export) { l.Add(("Hướng dẫn vận chuyển (SI)", true)); if (mode == TransportMode.SeaFcl) l.Add(("Phiếu cân VGM", true)); }
                else { l.Add(("Giấy báo hàng đến (Arrival notice)", true)); l.Add(("Lệnh giao hàng (D/O)", true)); }
                break;
            case TransportMode.Air: l.Add(("Vận đơn hàng không (AWB)", true)); if (dir == TradeDirection.Import) l.Add(("Giấy báo hàng đến", true)); break;
            case TransportMode.CrossBorder: l.Add(("Vận đơn đường bộ / Manifest", true)); l.Add(("Giấy phép liên vận", true)); break;
            case TransportMode.Express: l.Add(("Vận đơn chuyển phát", true)); break;
        }
        l.Add(("Tờ khai hải quan", true)); l.Add(("Chứng nhận xuất xứ (C/O)", false));
        if (dir == TradeDirection.Export) l.Add(("Chứng thư kiểm dịch / hun trùng", false));
        return l;
    }

    public async Task<PagedResult<ShipmentListItem>> ListAsync(string? search, ShipmentStatus? status, TransportMode? mode, bool openOnly, int page, int pageSize = 30, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingView);
        await using var db = dbf.Create();
        var q = db.Set<Shipment>().AsNoTracking();
        if (status is { } s) q = q.Where(x => x.Status == s);
        if (mode is { } m) q = q.Where(x => x.Mode == m);
        if (openOnly) q = q.Where(x => x.Status < ShipmentStatus.Closed);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var p = $"%{search.Trim()}%";
            q = q.Where(x => EF.Functions.ILike(x.Code, p) || (x.MasterNo != null && EF.Functions.ILike(x.MasterNo, p)) || (x.BookingNo != null && EF.Functions.ILike(x.BookingNo, p)) || (x.VesselFlight != null && EF.Functions.ILike(x.VesselFlight, p))
                             || x.Containers.Any(c => EF.Functions.ILike(c.Number, p)) || x.Orders.Any(o => EF.Functions.ILike(o.Order!.Code, p) || (o.HouseNo != null && EF.Functions.ILike(o.HouseNo, p))));
        }
        return await q.OrderByDescending(x => x.CreatedAt).Select(x => new ShipmentListItem(x.Id, x.Code, x.Mode, x.Direction, x.Status, x.Carrier!.Name, x.MasterNo, x.BookingNo, x.VesselFlight, x.Voyage, x.OriginPort!.Name, x.DestPort!.Name,
            x.Etd, x.Eta, x.Atd, x.Ata, x.Orders.Count, x.Containers.Count, db.Set<ShipmentDocument>().Count(d => d.ShipmentId == x.Id && d.Required && d.Status == DocStatus.Missing))).ToPagedAsync(page, pageSize, ct);
    }

    /// <summary>Đơn quốc tế đã xác nhận, chưa thuộc lô nào.</summary>
    public async Task<List<ShipCandidate>> CandidatesAsync(TransportMode? mode = null, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingView);
        await using var db = dbf.Create();
        var q = db.Set<TransportOrder>().AsNoTracking().Where(o => o.Mode >= TransportMode.SeaFcl && (o.Status == OrderStatus.Confirmed || o.Status == OrderStatus.Planned || o.Status == OrderStatus.InTransit)
            && !db.Set<ShipmentOrder>().Any(s => s.OrderId == o.Id && s.Shipment!.Status != ShipmentStatus.Cancelled));
        if (mode is { } m) q = q.Where(o => o.Mode == m);
        return await q.OrderBy(o => o.DeliveryDue ?? o.CreatedAt).Take(200).Select(o => new ShipCandidate(o.Id, o.Code, o.Customer!.Name, o.Mode, o.Direction, o.Origin != null ? o.Origin.Name : o.PickupAddress, o.Destination != null ? o.Destination.Name : o.DeliveryAddress,
            o.GrossKg, o.Cbm, o.Containers, o.ContainerType, o.DeliveryDue)).ToListAsync(ct);
    }

    public async Task<ShipmentDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingView);
        await using var db = dbf.Create();
        var s = await db.Set<Shipment>().AsNoTracking().Include(x => x.Carrier).Include(x => x.Agent).Include(x => x.OriginPort).Include(x => x.DestPort).Include(x => x.Containers).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("lô hàng");
        var orders = await db.Set<ShipmentOrder>().AsNoTracking().Where(x => x.ShipmentId == id).OrderBy(x => x.Order!.Code)
            .Select(x => new ShipmentOrderView(x.OrderId, x.Order!.Code, x.Order.Customer!.Name, x.Order.CargoDescription, x.Order.Packages, x.Order.GrossKg, x.Order.Cbm, x.Order.ChargeableQty, x.Order.Status, x.HouseNo, x.Freight)).ToListAsync(ct);
        var docs = await db.Set<ShipmentDocument>().AsNoTracking().Where(d => d.ShipmentId == id).OrderBy(d => d.SortOrder).ToListAsync(ct);
        var ids = docs.Select(d => d.Id).ToList();
        var files = await db.Set<Attachment>().Where(a => a.OwnerType == EntityTypes.ShipmentDoc && ids.Contains(a.OwnerId)).GroupBy(a => a.OwnerId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var customs = await db.Set<CustomsDeclaration>().AsNoTracking().Include(c => c.Order).Where(c => c.ShipmentId == id).OrderBy(c => c.DeclaredAt).ToListAsync(ct);
        return new ShipmentDetail(s, s.Carrier?.Name, s.Agent?.Name, s.OriginPort?.Name, s.DestPort?.Name, orders, s.Containers.OrderBy(c => c.Number).Select(c => View(c, s, clock.Today)).ToList(),
            docs.Select(d => new DocumentView(d, files.GetValueOrDefault(d.Id))).ToList(), customs.Select(c => new CustomsView(c, c.Order!.Code)).ToList());
    }

    /// <summary>Hạn DEM: ngày tàu đến + số ngày miễn phí. Hạn DET: ngày kéo cont + số ngày miễn phí. Chỉ tính cho hàng nhập.</summary>
    public static ContainerView View(ShipContainer c, Shipment s, DateOnly today)
    {
        if (s.Direction != TradeDirection.Import) return new ContainerView(c, null, null, 0, 0);
        var arrived = (s.Ata ?? s.Eta) is { } a ? VnTime.DateOf(a) : (DateOnly?)null;
        var dem = arrived?.AddDays(c.FreeDemDays); var det = c.GateOut?.AddDays(c.FreeDetDays);
        var demOver = dem is { } d && s.Ata is not null ? Math.Max(0, (c.GateOut ?? today).DayNumber - d.DayNumber) : 0;
        var detOver = det is { } t ? Math.Max(0, (c.EmptyReturn ?? today).DayNumber - t.DayNumber) : 0;
        return new ContainerView(c, dem, det, demOver, detOver);
    }

    /// <summary>Lập / sửa lô. Đơn trong lô phải cùng phương thức và chiều hàng.</summary>
    public async Task<Guid> SaveAsync(Shipment m, List<Guid> orderIds, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        orderIds = orderIds.Distinct().ToList();
        var master = TextUtil.Trim(m.MasterNo)?.ToUpperInvariant();
        new Guard().Require(SalesText.IsInternational(m.Mode), "Mode", "Lô quốc tế cần phương thức quốc tế.").Require(m.Direction != TradeDirection.Domestic, "Direction", "Chọn xuất khẩu hoặc nhập khẩu.")
            .Require(orderIds.Count > 0, "Orders", "Chọn ít nhất một đơn hàng.").Require(m.OriginPortId is not null && m.DestPortId is not null && m.OriginPortId != m.DestPortId, "OriginPortId", "Chọn nơi đi và nơi đến khác nhau.")
            .Require(m.Eta is null || m.Etd is null || m.Eta > m.Etd, "Eta", "ETA phải sau ETD.").Require(m.CutOff is null || m.Etd is null || m.CutOff <= m.Etd, "CutOff", "Hạn hạ hàng phải trước ETD.")
            .Require(m.Mode != TransportMode.Air || master is null || ShippingNumbers.IsAwb(master), "MasterNo", "Số MAWB sai số kiểm tra. Định dạng: 3 số mã hãng và 8 số.").ThrowIfInvalid();
        await using var db = dbf.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var s = await db.Set<Shipment>().Include(x => x.Orders).FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (s is null)
        {
            s = new Shipment { Code = await Numbering.NextAsync(db, "LO", clock.Today, ct), Mode = m.Mode, Direction = m.Direction };
            db.Set<Shipment>().Add(s);
            var i = 0;
            foreach (var (name, required) in Checklist(m.Mode, m.Direction)) db.Set<ShipmentDocument>().Add(new ShipmentDocument { ShipmentId = s.Id, Name = name, Required = required, SortOrder = i++ });
        }
        else if (s.Status >= ShipmentStatus.Closed) throw new AppException("Lô đã đóng hoặc đã huỷ.");
        else if (s.Mode != m.Mode || s.Direction != m.Direction) throw new AppException("Không đổi phương thức, chiều hàng của lô đã lập. Huỷ lô và lập lô mới.");
        var orders = await db.Set<TransportOrder>().Where(o => orderIds.Contains(o.Id)).ToListAsync(ct);
        if (orders.Count != orderIds.Count) throw new ValidationException("Có đơn hàng không tồn tại.");
        var old = s.Orders.Select(x => x.OrderId).ToHashSet();
        foreach (var o in orders)
        {
            if (o.Mode != s.Mode || o.Direction != s.Direction) throw new ValidationException($"Đơn {o.Code} khác phương thức hoặc chiều hàng với lô.");
            if (old.Contains(o.Id)) continue;
            if (!o.IsOpen) throw new ValidationException($"Đơn {o.Code} chưa xác nhận hoặc đã đóng.");
            if (await db.Set<ShipmentOrder>().AnyAsync(x => x.OrderId == o.Id && x.ShipmentId != s.Id && x.Shipment!.Status != ShipmentStatus.Cancelled, ct)) throw new ValidationException($"Đơn {o.Code} đã thuộc lô khác.");
            s.Orders.Add(new ShipmentOrder { ShipmentId = s.Id, OrderId = o.Id });
            OrderFlow.Advance(o, OrderStatus.Planned);
        }
        if (s.Status != ShipmentStatus.Booked && old.Except(orderIds).Any()) throw new AppException("Lô đã khởi hành, không gỡ đơn ra được.");
        foreach (var r in s.Orders.Where(x => !orderIds.Contains(x.OrderId)).ToList())
        {
            s.Orders.Remove(r);
            await ReleaseAsync(db, r.OrderId, ct);
        }
        s.CarrierId = m.CarrierId; s.AgentId = m.AgentId; s.BookingNo = TextUtil.Trim(m.BookingNo)?.ToUpperInvariant(); s.MasterNo = master is null ? null : s.Mode == TransportMode.Air ? ShippingNumbers.FormatAwb(master) : master;
        s.VesselFlight = TextUtil.Trim(m.VesselFlight)?.ToUpperInvariant(); s.Voyage = TextUtil.Trim(m.Voyage)?.ToUpperInvariant(); s.OriginPortId = m.OriginPortId; s.DestPortId = m.DestPortId;
        var etaChanged = s.Eta is { } e0 && m.Eta is { } e1 && e0 != e1 && s.Status < ShipmentStatus.Arrived;
        s.Etd = m.Etd; s.Eta = m.Eta; s.CutOff = m.CutOff; s.DocCutOff = m.DocCutOff; s.Note = TextUtil.Trim(m.Note);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (etaChanged)
            foreach (var o in orders) await notify.NotifyAsync(await directory.CustomerUsersAsync(o.CustomerId, ct), $"{o.Code}: đổi ngày đến dự kiến", $"ETA mới {VnTime.ToLocal(s.Eta!.Value):dd/MM/yyyy HH:mm}.", $"app://order/{o.Id}", "forwarding", ct: ct);
        return s.Id;
    }

    private static async Task ReleaseAsync(IAppDb db, Guid orderId, CancellationToken ct)
    {
        var o = await db.Set<TransportOrder>().FirstAsync(x => x.Id == orderId, ct);
        if (o.Status == OrderStatus.Planned) o.Status = OrderStatus.Confirmed;
    }

    public async Task SetHouseAsync(Guid shipmentId, Guid orderId, string? houseNo, FreightTerm freight, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        await using var db = dbf.Create();
        var x = await db.Set<ShipmentOrder>().FirstOrDefaultAsync(y => y.ShipmentId == shipmentId && y.OrderId == orderId, ct) ?? throw new NotFoundException("đơn trong lô");
        x.HouseNo = TextUtil.Trim(houseNo)?.ToUpperInvariant(); x.Freight = freight;
        await db.SaveChangesAsync(ct);
    }

    public async Task DepartAsync(Guid id, DateTime atUtc, CancellationToken ct = default)
    {
        await MoveAsync(id, ShipmentStatus.Booked, ShipmentStatus.Departed, atUtc, "Lô không ở trạng thái đã đặt chỗ.", ct, check: x => string.IsNullOrEmpty(x.MasterNo) ? $"Nhập {MasterLabel(x.Mode)} trước khi ghi khởi hành." : null);
    }

    public async Task ArriveAsync(Guid id, DateTime atUtc, CancellationToken ct = default) =>
        await MoveAsync(id, ShipmentStatus.Departed, ShipmentStatus.Arrived, atUtc, "Lô chưa khởi hành hoặc đã đến.", ct, check: x => atUtc <= x.Atd ? "Ngày đến phải sau ngày khởi hành." : null);

    private async Task<Shipment> MoveAsync(Guid id, ShipmentStatus from, ShipmentStatus to, DateTime at, string error, CancellationToken ct, Func<Shipment, string?> check)
    {
        me.Require(Permissions.ForwardingManage);
        if (at > clock.UtcNow.AddMinutes(10)) throw new ValidationException("Thời điểm thực tế không được ở tương lai.");
        await using var db = dbf.Create();
        var s = await db.Set<Shipment>().Include(x => x.Orders).ThenInclude(o => o.Order).Include(x => x.OriginPort).Include(x => x.DestPort).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("lô hàng");
        if (s.Status != from) throw new AppException(error);
        if (check(s) is { } msg) throw new ValidationException(msg);
        s.Status = to;
        var depart = to == ShipmentStatus.Departed;
        if (depart) s.Atd = at; else s.Ata = at;
        var place = depart ? s.OriginPort?.Name : s.DestPort?.Name;
        var note = depart ? $"{s.VesselFlight} {s.Voyage}".Trim() : null;
        foreach (var x in s.Orders) { OrderFlow.Advance(x.Order!, OrderStatus.InTransit); OrderFlow.Add(db, x.OrderId, depart ? MilestoneCode.Departed : MilestoneCode.Arrived, at, place, string.IsNullOrEmpty(note) ? null : note); }
        await db.SaveChangesAsync(ct);
        foreach (var x in s.Orders)
            await notify.NotifyAsync(await directory.CustomerUsersAsync(x.Order!.CustomerId, ct), $"{x.Order.Code}: {(depart ? "đã khởi hành" : "đã đến")}", $"{place}{(depart && s.Eta is { } e ? $". Dự kiến đến {VnTime.ToLocal(e):dd/MM/yyyy}" : "")}.", $"app://order/{x.OrderId}", "forwarding", ct: ct);
        return s;
    }

    /// <summary>Đóng lô khi chứng từ bắt buộc đã đủ.</summary>
    public async Task CloseAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        await using var db = dbf.Create();
        var s = await db.Set<Shipment>().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("lô hàng");
        if (s.Status != ShipmentStatus.Arrived) throw new AppException("Chỉ đóng lô đã đến.");
        var missing = await db.Set<ShipmentDocument>().Where(d => d.ShipmentId == id && d.Required && d.Status == DocStatus.Missing).Select(d => d.Name).ToListAsync(ct);
        if (missing.Count > 0) throw new AppException($"Còn thiếu chứng từ: {string.Join(", ", missing)}.");
        s.Status = ShipmentStatus.Closed;
        await db.SaveChangesAsync(ct);
    }

    public async Task CancelAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        await using var db = dbf.Create();
        var s = await db.Set<Shipment>().Include(x => x.Orders).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("lô hàng");
        if (s.Status != ShipmentStatus.Booked) throw new AppException("Lô đã khởi hành, không huỷ được.");
        if (await db.Set<Charge>().AnyAsync(c => c.ShipmentId == id, ct)) throw new AppException("Lô đã có chi phí. Xoá chi phí trước khi huỷ.");
        s.Status = ShipmentStatus.Cancelled;
        foreach (var o in s.Orders) await ReleaseAsync(db, o.OrderId, ct);
        await db.SaveChangesAsync(ct);
    }

    // ---------------- Container ----------------
    public async Task SaveContainerAsync(ShipContainer m, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        var no = (m.Number ?? "").Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();
        new Guard().Require(ShippingNumbers.IsContainer(no), "Number", "Số container sai định dạng hoặc sai số kiểm tra (ISO 6346).").Require(m.FreeDemDays is >= 0 and <= 60 && m.FreeDetDays is >= 0 and <= 60, "FreeDemDays", "Số ngày miễn phí từ 0 đến 60.")
            .Require(m.VgmKg is null or > 0 and < 40000, "VgmKg", "VGM không hợp lệ.").Require(m.EmptyReturn is null || m.GateOut is not null && m.EmptyReturn >= m.GateOut, "EmptyReturn", "Ngày trả vỏ phải sau ngày kéo container.").ThrowIfInvalid();
        await using var db = dbf.Create();
        var s = await db.Set<Shipment>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == m.ShipmentId, ct) ?? throw new NotFoundException("lô hàng");
        if (s.Status == ShipmentStatus.Cancelled) throw new AppException("Lô đã huỷ.");
        if (s.Mode is not (TransportMode.SeaFcl or TransportMode.SeaLcl)) throw new ValidationException("Chỉ lô đường biển có container.");
        if (await db.Set<ShipContainer>().AnyAsync(c => c.ShipmentId == m.ShipmentId && c.Number == no && c.Id != m.Id, ct)) throw new ValidationException("Container đã có trong lô.");
        var e = await db.Set<ShipContainer>().FirstOrDefaultAsync(c => c.Id == m.Id, ct);
        if (e is null) { e = new ShipContainer { ShipmentId = m.ShipmentId }; db.Set<ShipContainer>().Add(e); }
        e.Number = no; e.Type = m.Type; e.SealNo = TextUtil.Trim(m.SealNo)?.ToUpperInvariant(); e.VgmKg = m.VgmKg; e.FreeDemDays = m.FreeDemDays; e.FreeDetDays = m.FreeDetDays; e.GateOut = m.GateOut; e.EmptyReturn = m.EmptyReturn;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteContainerAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        await using var db = dbf.Create();
        var c = await db.Set<ShipContainer>().FirstOrDefaultAsync(x => x.Id == id, ct); if (c is null) return;
        if (await db.Set<Shipment>().AnyAsync(s => s.Id == c.ShipmentId && s.Status != ShipmentStatus.Booked, ct)) throw new AppException("Lô đã khởi hành, không xoá container.");
        db.Set<ShipContainer>().Remove(c);
        await db.SaveChangesAsync(ct);
    }

    // ---------------- Chứng từ ----------------
    public async Task SaveDocumentAsync(ShipmentDocument m, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        if (string.IsNullOrWhiteSpace(m.Name)) throw new ValidationException("Nhập tên chứng từ.");
        await using var db = dbf.Create();
        var e = await db.Set<ShipmentDocument>().FirstOrDefaultAsync(d => d.Id == m.Id, ct);
        if (e is null) { e = new ShipmentDocument { ShipmentId = m.ShipmentId, SortOrder = 100 }; db.Set<ShipmentDocument>().Add(e); }
        var share = m.Shared && !e.Shared;
        if (share && !await db.Set<Attachment>().AnyAsync(a => a.OwnerType == EntityTypes.ShipmentDoc && a.OwnerId == e.Id, ct)) throw new ValidationException("Tải file lên trước khi chia sẻ cho khách.");
        if (share && await db.Set<ShipmentOrder>().Where(o => o.ShipmentId == e.ShipmentId).Select(o => o.Order!.CustomerId).Distinct().CountAsync(ct) > 1)
            throw new ValidationException("Lô có hàng của nhiều khách. Đưa file vào đơn của từng khách thay vì chia sẻ chung.");
        e.Name = m.Name.Trim(); e.DocNo = TextUtil.Trim(m.DocNo); e.Status = m.Status; e.Required = m.Required; e.Shared = m.Shared;
        await db.SaveChangesAsync(ct);
        if (share)
            foreach (var o in await db.Set<ShipmentOrder>().Where(o => o.ShipmentId == e.ShipmentId).Select(o => new { o.OrderId, o.Order!.Code, o.Order.CustomerId }).ToListAsync(ct))
                await notify.NotifyAsync(await directory.CustomerUsersAsync(o.CustomerId, ct), $"{o.Code}: có chứng từ mới", e.Name, $"app://order/{o.OrderId}", "forwarding", ct: ct);
    }

    // ---------------- Hải quan ----------------
    public async Task DeclareAsync(CustomsDeclaration m, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        var no = (m.Number ?? "").Trim();
        new Guard().Require(ShippingNumbers.IsDeclaration(no), "Number", "Số tờ khai gồm 12 chữ số.").Require(m.ImportDuty >= 0 && m.VatAmount >= 0, "ImportDuty", "Tiền thuế không được âm.").Require(m.DeclaredAt <= clock.UtcNow.AddMinutes(10), "DeclaredAt", "Ngày khai không được ở tương lai.").ThrowIfInvalid();
        await using var db = dbf.Create();
        if (!await db.Set<ShipmentOrder>().AnyAsync(x => x.ShipmentId == m.ShipmentId && x.OrderId == m.OrderId, ct)) throw new ValidationException("Đơn không thuộc lô này.");
        if (await db.Set<CustomsDeclaration>().AnyAsync(x => x.Number == no && x.Id != m.Id, ct)) throw new ValidationException("Số tờ khai đã tồn tại.");
        var e = await db.Set<CustomsDeclaration>().FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (e is null)
        {
            e = new CustomsDeclaration { ShipmentId = m.ShipmentId, OrderId = m.OrderId };
            db.Set<CustomsDeclaration>().Add(e);
            OrderFlow.Add(db, m.OrderId, MilestoneCode.CustomsDeclared, m.DeclaredAt, m.CustomsOffice, $"Tờ khai {no}", isPublic: false);
        }
        else if (e.Status != CustomsStatus.Declared) throw new AppException("Tờ khai đã thông quan hoặc đã huỷ.");
        e.Number = no; e.TypeCode = TextUtil.Trim(m.TypeCode)?.ToUpperInvariant(); e.CustomsOffice = TextUtil.Trim(m.CustomsOffice); e.DeclaredAt = m.DeclaredAt; e.Channel = m.Channel; e.ImportDuty = m.ImportDuty; e.VatAmount = m.VatAmount;
        await db.SaveChangesAsync(ct);
    }

    public async Task ClearAsync(Guid id, DateTime atUtc, CancellationToken ct = default)
    {
        me.Require(Permissions.ForwardingManage);
        await using var db = dbf.Create();
        var e = await db.Set<CustomsDeclaration>().Include(x => x.Order).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("tờ khai");
        if (e.Status != CustomsStatus.Declared) throw new AppException("Tờ khai đã được xử lý.");
        if (e.Channel == CustomsChannel.Pending) throw new ValidationException("Cập nhật kết quả phân luồng trước khi thông quan.");
        if (atUtc < e.DeclaredAt || atUtc > clock.UtcNow.AddMinutes(10)) throw new ValidationException("Thời điểm thông quan không hợp lệ.");
        e.Status = CustomsStatus.Cleared; e.ClearedAt = atUtc;
        OrderFlow.Add(db, e.OrderId, MilestoneCode.CustomsCleared, atUtc, e.CustomsOffice);
        await db.SaveChangesAsync(ct);
        await notify.NotifyAsync(await directory.CustomerUsersAsync(e.Order!.CustomerId, ct), $"{e.Order.Code}: đã thông quan", $"Tờ khai {e.Number}, {ChannelName(e.Channel).ToLowerInvariant()}.", $"app://order/{e.OrderId}", "forwarding", ct: ct);
    }

    /// <summary>Thông tin lô và chứng từ được chia sẻ cho khách của đơn.</summary>
    public async Task<CustomerShipment?> ForOrderAsync(Guid orderId, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        if (me.IsCustomer) { if (!await db.Set<TransportOrder>().AnyAsync(o => o.Id == orderId && o.CustomerId == me.PartnerId, ct)) throw new NotFoundException("đơn hàng"); }
        else me.Require(Permissions.OrderView);
        var x = await db.Set<ShipmentOrder>().AsNoTracking().Include(o => o.Shipment!).ThenInclude(s => s.OriginPort).Include(o => o.Shipment!).ThenInclude(s => s.DestPort).Include(o => o.Shipment!).ThenInclude(s => s.Containers)
            .FirstOrDefaultAsync(o => o.OrderId == orderId && o.Shipment!.Status != ShipmentStatus.Cancelled, ct);
        if (x?.Shipment is not { } s) return null;
        var docs = await db.Set<ShipmentDocument>().AsNoTracking().Where(d => d.ShipmentId == s.Id && d.Shared)
            .Join(db.Set<Attachment>().Where(a => a.OwnerType == EntityTypes.ShipmentDoc), d => d.Id, a => a.OwnerId, (d, a) => new CustomerDocument(d.Id, d.Name, d.DocNo, a.Id, a.FileName)).ToListAsync(ct);
        // container của lô gom nhiều khách không thuộc riêng ai: chỉ hiện cho lô FCL
        return new CustomerShipment(s.Code, s.Mode == TransportMode.SeaLcl ? null : s.MasterNo, x.HouseNo, s.VesselFlight, s.Voyage, s.OriginPort?.Name, s.DestPort?.Name, s.Etd, s.Eta, s.Atd, s.Ata, s.Mode == TransportMode.SeaFcl ? s.Containers.Select(c => c.Number).ToList() : [], docs);
    }
}

/// <summary>Nhắc hạn cắt máng, hạn chứng từ trước 24 giờ và container sắp hết ngày miễn phí DEM / DET trước 2 ngày.</summary>
internal sealed class ForwardingDeadlineJob(IAppDbFactory dbf, IClock clock, INotificationService notify, IDirectory directory) : IScheduledJob
{
    public string Name => "Nhắc hạn lô quốc tế";
    public TimeSpan Interval => TimeSpan.FromHours(1);
    public async Task RunAsync(CancellationToken ct)
    {
        await using var db = dbf.Create();
        var now = clock.UtcNow; var soon = now.AddHours(24); var today = clock.Today;
        var staff = await directory.StaffWithPermissionAsync(Permissions.ForwardingManage, ct);
        foreach (var s in await db.Set<Shipment>().AsNoTracking().Where(s => s.Status == ShipmentStatus.Booked && ((s.CutOff > now && s.CutOff < soon) || (s.DocCutOff > now && s.DocCutOff < soon))).ToListAsync(ct))
        {
            if (s.CutOff > now && s.CutOff < soon) await notify.NotifyAsync(staff, $"{s.Code}: sắp đến hạn hạ hàng", $"{VnTime.ToLocal(s.CutOff.Value):HH:mm dd/MM/yyyy}", $"/shipments/{s.Id}", "forwarding", $"cut-{s.Id}-{s.CutOff:yyyyMMddHHmm}", ct: ct);
            if (s.DocCutOff > now && s.DocCutOff < soon) await notify.NotifyAsync(staff, $"{s.Code}: sắp đến hạn nộp chứng từ", $"{VnTime.ToLocal(s.DocCutOff.Value):HH:mm dd/MM/yyyy}", $"/shipments/{s.Id}", "forwarding", $"doc-{s.Id}-{s.DocCutOff:yyyyMMddHHmm}", ct: ct);
        }
        foreach (var s in await db.Set<Shipment>().AsNoTracking().Include(s => s.Containers).Where(s => s.Direction == TradeDirection.Import && s.Ata != null && s.Status < ShipmentStatus.Closed && s.Containers.Any(c => c.EmptyReturn == null)).ToListAsync(ct))
            foreach (var v in s.Containers.Where(c => c.EmptyReturn is null).Select(c => ShipmentService.View(c, s, today)))
            {
                var (what, date) = v.C.GateOut is null ? ("lưu bãi (DEM)", v.DemDeadline) : ("trả vỏ (DET)", v.DetDeadline);
                if (date is { } d && d <= today.AddDays(2)) await notify.NotifyAsync(staff, $"{v.C.Number}: {(d < today ? "quá hạn" : "sắp hết hạn")} {what}", $"Lô {s.Code}, hạn miễn phí {d:dd/MM/yyyy}.", $"/shipments/{s.Id}", "forwarding", $"dem-{v.C.Id}-{what[..3]}-{(d < today ? today : d):yyyyMMdd}", ct: ct);
            }
    }
}

internal sealed class ShipmentDocPolicy(IAppDbFactory dbf) : IAttachmentAccessPolicy
{
    public string OwnerType => EntityTypes.ShipmentDoc;
    public async Task<bool> CanViewAsync(Guid ownerId, ICurrentUser user, CancellationToken ct)
    {
        if (!user.IsCustomer) return user.HasPermission(Permissions.ForwardingView);
        await using var db = dbf.Create();
        return await db.Set<ShipmentDocument>().AnyAsync(d => d.Id == ownerId && d.Shared && d.Shipment!.Orders.Any(o => o.Order!.CustomerId == user.PartnerId), ct);
    }
    public Task<bool> CanEditAsync(Guid ownerId, ICurrentUser user, CancellationToken ct) => Task.FromResult(user.HasPermission(Permissions.ForwardingManage));
}

internal sealed class ForwardingDashboard(IAppDbFactory dbf, IClock clock, ICurrentUser me, ShipmentService svc) : IDashboardContributor
{
    public async Task<IEnumerable<DashboardItem>> GetAsync(CancellationToken ct)
    {
        if (!me.HasPermission(Permissions.ForwardingView)) return [];
        await using var db = dbf.Create();
        var now = clock.UtcNow; var soon = now.AddHours(48);
        var wait = (await svc.CandidatesAsync(null, ct)).Count;
        var cut = await db.Set<Shipment>().CountAsync(s => s.Status == ShipmentStatus.Booked && s.CutOff > now && s.CutOff < soon, ct);
        var arrive = await db.Set<Shipment>().CountAsync(s => s.Status == ShipmentStatus.Departed && s.Eta < soon, ct);
        return [new("forwarding", "Đơn quốc tế chờ lập lô", wait, "/shipments?new=1", wait > 0 ? "warning" : "info"), new("forwarding", "Lô đến hạn hạ hàng trong 48 giờ", cut, "/shipments?status=Booked", cut > 0 ? "warning" : "info"),
            new("forwarding", "Lô sắp đến trong 48 giờ", arrive, "/shipments?status=Departed")];
    }
}

public static class ForwardingModule
{
    public static IServiceCollection AddForwardingModule(this IServiceCollection s)
    {
        s.AddScoped<ShipmentService>(); s.AddScoped<IScheduledJob, ForwardingDeadlineJob>(); s.AddScoped<IAttachmentAccessPolicy, ShipmentDocPolicy>(); s.AddScoped<IDashboardContributor, ForwardingDashboard>();
        return s;
    }
}
