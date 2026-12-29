using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Finance;
using TransportManager.Modules.Fleet;
using TransportManager.Modules.Forwarding;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TransportManager.Tests;

/// <summary>Chạy trên PostgreSQL thật (biến TRANSPORT_TEST_DB). Không có PostgreSQL thì bỏ qua.</summary>
[Collection("db")]
public class IntegrationTests(DbFixture fx)
{
    private const string Customer1 = "0903000001", Customer2 = "0903000002", Driver1 = "0904000001", Driver2 = "0904000002";
    private static readonly StopAction Act = new(10.8, 106.7, "Anh Nhận", null, null);
    private static int _slot;
    /// <summary>Khung giờ riêng cho từng test để không đụng lịch xe của nhau.</summary>
    private static DateTime NextSlot() => DateTime.UtcNow.Date.AddDays(30 + 3 * Interlocked.Increment(ref _slot)).AddHours(1);

    private async Task<Guid> NewOrderAsync(string customer = "KH004", TransportMode mode = TransportMode.Ltl, decimal kg = 500, decimal cbm = 2, string from = "KHO-TD", string to = "KHO-HN", TradeDirection dir = TradeDirection.Domestic, bool confirm = true, int cont = 0)
    {
        await fx.As("kinhdoanh");
        var svc = fx.Get<OrderService>();
        var id = await svc.SaveAsync(new OrderEdit { CustomerId = await fx.IdAsync<Partner>(p => p.Code == customer), Mode = mode, Direction = dir, OriginId = await fx.IdAsync<Location>(l => l.Code == from), DestinationId = await fx.IdAsync<Location>(l => l.Code == to), CargoDescription = "Hàng test", Packages = 10, GrossKg = kg, Cbm = cbm, Containers = cont });
        if (confirm) await svc.ConfirmAsync(id);
        return id;
    }

    private async Task<Guid> NewTripAsync(DateTime start, Guid? vehicle, Guid? driver, params Guid[] orders)
    {
        await fx.As("dieuphoi");
        return await fx.Get<TripService>().SaveAsync(new TripEdit { VehicleId = vehicle, DriverId = driver, PlannedStart = start, PlannedEnd = start.AddHours(8), Orders = orders.Select(o => new TripOrderInput(o, TripLeg.Full)).ToList() });
    }

    private Task<Guid> Veh(string plate) => fx.IdAsync<Vehicle>(v => v.Plate == plate);
    private Task<Guid> Drv(string code) => fx.IdAsync<Driver>(v => v.Code == code);
    private async Task<OrderStatus> StatusOf(Guid o) { await using var db = fx.Get<IAppDbFactory>().Create(); return await db.Set<TransportOrder>().Where(x => x.Id == o).Select(x => x.Status).SingleAsync(); }

    [Fact]
    public async Task Dang_nhap_dung_loai_tai_khoan()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var auth = fx.Get<AuthService>();
        await Assert.ThrowsAsync<AppException>(() => auth.LoginAsync(Customer1, "Demo@2026", webOnlyStaff: true));
        await Assert.ThrowsAsync<AppException>(() => auth.LoginAsync(Driver1, "Demo@2026", webOnlyStaff: true));
        Assert.Equal(UserKind.Driver, (await auth.LoginAsync(Driver1, "Demo@2026", webOnlyStaff: false)).Kind);
        var c = await auth.LoginAsync(Customer1, "Demo@2026", webOnlyStaff: false);
        Assert.Equal(UserKind.Customer, c.Kind); Assert.Empty(c.Permissions); Assert.NotNull(c.PartnerId);
    }

    [Fact]
    public async Task Khach_chi_thay_don_cua_minh()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As(Customer1);
        var svc = fx.Get<OrderService>();
        var mine = await svc.MyOrdersAsync(null, false, 1);
        Assert.NotEmpty(mine.Items);
        var other = await fx.IdAsync<TransportOrder>(o => o.Customer!.Code == "KH002");
        await Assert.ThrowsAsync<NotFoundException>(() => svc.GetAsync(other));
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.ListAsync(null, null, false, null, null, null, false, 1));
        await Assert.ThrowsAsync<ForbiddenException>(() => fx.Get<ChargeService>().ListAsync(mine.Items[0].Id, null));
        await Assert.ThrowsAsync<ForbiddenException>(() => fx.Get<ChargeService>().PnlAsync(mine.Items[0].Id));
        await Assert.ThrowsAsync<NotFoundException>(() => fx.Get<TripService>().ForOrderAsync(other));
        await Assert.ThrowsAsync<NotFoundException>(() => fx.Get<ShipmentService>().ForOrderAsync(other));
        await Assert.ThrowsAsync<ForbiddenException>(() => fx.Get<TripService>().ListAsync(null, null, false, null, 1));
        await Assert.ThrowsAsync<ForbiddenException>(() => fx.Get<ReportService>().SnapshotAsync());
    }

    [Fact]
    public async Task Tra_cuu_cong_khai_khong_lo_thong_tin_khach()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await using var db = fx.Get<IAppDbFactory>().Create();
        var o = await db.Set<TransportOrder>().Include(x => x.Customer).FirstAsync(x => x.Status == OrderStatus.InTransit);
        fx.User.UserId = null; fx.User.Perms = []; fx.User.IsCustomer = fx.User.IsDriver = false;
        var t = await fx.Get<OrderService>().TrackAsync(o.TrackingCode.ToLowerInvariant());
        Assert.NotNull(t); Assert.NotEmpty(t.Milestones);
        var json = System.Text.Json.JsonSerializer.Serialize(t);
        Assert.DoesNotContain(o.Customer!.Name, json); Assert.DoesNotContain(o.PickupPhone ?? "0905", json);
        Assert.Null(await fx.Get<OrderService>().TrackAsync(o.Code));
    }

    [Fact]
    public async Task Database_chan_trung_xe_va_tai_xe()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var t0 = NextSlot(); var v1 = await Veh("51C-222.22"); var v2 = await Veh("51C-444.44"); var d1 = await Drv("TX002"); var d2 = await Drv("TX003");
        await NewTripAsync(t0, v1, d1, await NewOrderAsync());
        var o2 = await NewOrderAsync();
        var ex = await Assert.ThrowsAsync<ValidationException>(() => NewTripAsync(t0.AddHours(4), v1, d2, o2));
        Assert.Contains("Xe đã có chuyến", ex.Message);
        ex = await Assert.ThrowsAsync<ValidationException>(() => NewTripAsync(t0.AddHours(4), v2, d1, o2));
        Assert.Contains("Tài xế đã có chuyến", ex.Message);
        Assert.Equal(OrderStatus.Confirmed, await StatusOf(o2));   // giao dịch lỗi không để lại thay đổi
        await NewTripAsync(t0.AddHours(8), v1, d1, o2);            // nối tiếp ngay sau chuyến trước thì được
        // chặn cả khi ghi thẳng vào database
        await using var db = fx.Get<IAppDbFactory>().Create();
        db.Set<Trip>().Add(new Trip { Code = "CX-RAW", VehicleId = v1, PlannedStart = t0, PlannedEnd = t0.AddHours(1) });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Chan_qua_tai_va_don_da_xep_chuyen()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var t0 = NextSlot(); var small = await Veh("51C-111.11");
        var a = await NewOrderAsync(kg: 1500); var b = await NewOrderAsync(kg: 1400);
        var ex = await Assert.ThrowsAsync<ValidationException>(() => NewTripAsync(t0, small, null, a, b));
        Assert.Contains("Quá tải", ex.Message);
        await NewTripAsync(t0, small, null, a);
        ex = await Assert.ThrowsAsync<ValidationException>(() => NewTripAsync(t0.AddDays(1), small, null, a));
        Assert.Contains("chuyến khác", ex.Message);
        var notConfirmed = await NewOrderAsync(confirm: false);
        await Assert.ThrowsAsync<ValidationException>(() => NewTripAsync(t0.AddDays(1), small, null, notConfirmed));
    }

    [Fact]
    public async Task Tai_xe_chay_chuyen_tu_lay_den_giao()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var t0 = NextSlot(); var o = await NewOrderAsync("KH001");
        var tripId = await NewTripAsync(t0, await Veh("51C-111.11"), await Drv("TX001"), o);
        var svc = fx.Get<TripService>();

        await fx.As(Driver2);
        await Assert.ThrowsAsync<NotFoundException>(() => svc.GetAsync(tripId));   // tài xế khác không thấy

        await fx.As(Driver1);
        var trip = await svc.GetAsync(tripId);
        var (pick, drop) = (trip.Stops[0], trip.Stops[1]);
        await Assert.ThrowsAsync<AppException>(() => svc.ArriveAsync(pick.Id, Act));   // chưa bắt đầu chuyến
        await svc.StartAsync(tripId, trip.Trip.StartOdometer ?? 900_000, 10.8, 106.7);
        await Assert.ThrowsAsync<AppException>(() => svc.CompleteStopAsync(drop.Id, Act));   // chưa lấy hàng
        await svc.CompleteStopAsync(pick.Id, Act);
        Assert.Equal(OrderStatus.InTransit, await StatusOf(o));
        await svc.ArriveAsync(drop.Id, Act);
        await Assert.ThrowsAsync<ValidationException>(() => svc.CompleteStopAsync(drop.Id, Act));   // thiếu ảnh giao hàng
        var files = fx.Get<AttachmentService>();
        await using (var ms = new MemoryStream([0x89, 0x50, 0x4E, 0x47])) await files.UploadAsync(EntityTypes.TripStop, drop.Id, ms, "pod.png", "image/png", 4, "photo");
        await svc.AddExpenseAsync(tripId, null, 150_000, "Cầu đường");
        await svc.CompleteStopAsync(drop.Id, Act);
        Assert.Equal(TripStatus.Completed, (await svc.GetAsync(tripId)).Trip.Status);
        Assert.Equal(OrderStatus.Delivered, await StatusOf(o));

        // khách của đơn xem được ảnh giao hàng, khách khác thì không
        await fx.As(Customer1);
        Assert.Single(await files.ListAsync(EntityTypes.TripStop, drop.Id));
        Assert.Contains((await fx.Get<OrderService>().GetAsync(o)).Milestones, m => m.Code == MilestoneCode.Delivered);
        Assert.False(await files.CanEditAsync(EntityTypes.TripStop, drop.Id));
        await fx.As(Customer2);
        await Assert.ThrowsAsync<ForbiddenException>(() => files.ListAsync(EntityTypes.TripStop, drop.Id));

        // chi phí chỉ tính vào lãi lỗ sau khi duyệt
        await fx.As("giamdoc");
        Assert.Equal(0, (await fx.Get<ChargeService>().PnlAsync(o)).Cost);
        var e = (await svc.GetAsync(tripId)).Expenses.Single();
        await svc.DecideExpenseAsync(e.Id, true, null);
        Assert.Equal(150_000, (await fx.Get<ChargeService>().PnlAsync(o)).Cost);
    }

    [Fact]
    public async Task Giao_khong_thanh_cong_thi_don_cho_xep_lai()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var o = await NewOrderAsync();
        var tripId = await NewTripAsync(NextSlot(), await Veh("51D-666.66"), await Drv("TX005"), o);
        var svc = fx.Get<TripService>();
        await svc.StartAsync(tripId, null);
        var stops = (await svc.GetAsync(tripId)).Stops;
        await svc.CompleteStopAsync(stops[0].Id, Act);
        await svc.FailStopAsync(stops[1].Id, Act with { Reason = "Người nhận vắng" });
        Assert.Equal(TripStatus.Completed, (await svc.GetAsync(tripId)).Trip.Status);
        Assert.Contains(await svc.CandidatesAsync(), c => c.OrderId == o);
    }

    [Fact]
    public async Task Thue_xe_ngoai_tao_chi_phi_va_huy_chuyen_xoa_chi_phi()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var o = await NewOrderAsync(mode: TransportMode.Ftl, kg: 12000);
        await fx.As("dieuphoi");
        var svc = fx.Get<TripService>(); var t0 = NextSlot();
        var id = await svc.SaveAsync(new TripEdit { CarrierId = await fx.IdAsync<Partner>(p => p.Code == "NX01"), HireCost = 25_000_000, ExternalPlate = "60c-123.45", PlannedStart = t0, PlannedEnd = t0.AddDays(2), Orders = [new(o, TripLeg.Full)] });
        await fx.As("giamdoc");
        Assert.Equal(25_000_000, (await fx.Get<ChargeService>().PnlAsync(o)).Cost);
        await fx.As("dieuphoi");
        await svc.CancelAsync(id, "Khách dời lịch");
        Assert.Equal(OrderStatus.Confirmed, await StatusOf(o));
        await fx.As("giamdoc");
        Assert.Equal(0, (await fx.Get<ChargeService>().PnlAsync(o)).Cost);
    }

    [Fact]
    public async Task Bao_gia_theo_bang_gia_khach_dong_y_thanh_don()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("kinhdoanh");
        var cust = await fx.IdAsync<Partner>(p => p.Code == "KH001"); var from = await fx.IdAsync<Location>(l => l.Code == "SGN"); var to = await fx.IdAsync<Location>(l => l.Code == "NRT");
        var rates = fx.Get<RateService>(); var quotes = fx.Get<QuotationService>();
        var light = await rates.MatchAsync(RateSide.Sell, cust, TransportMode.Air, from, to, 40, 0.1m, 0, null);
        Assert.Equal(3.4m, light.Single().UnitPrice);
        var heavy = (await rates.MatchAsync(RateSide.Sell, cust, TransportMode.Air, from, to, 100, 1.2m, 0, null)).Single();
        Assert.Equal((200m, 2.9m), (heavy.Quantity, heavy.UnitPrice));   // 1,2 m³ = 200 kg, bậc từ 100 kg
        var q = new Quotation { CustomerId = cust, Mode = TransportMode.Air, Direction = TradeDirection.Export, OriginId = from, DestinationId = to, CargoDescription = "Bo mạch", GrossKg = 100, Cbm = 1.2m, ValidUntil = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)) };
        q.Lines.Add(new QuotationLine { Description = heavy.Description, Quantity = heavy.Quantity, UnitPrice = heavy.UnitPrice, Currency = "USD" });
        var id = await quotes.SaveAsync(q);
        await fx.As(Customer1);
        await Assert.ThrowsAsync<NotFoundException>(() => quotes.GetAsync(id));   // nháp thì khách chưa thấy
        await fx.As("kinhdoanh"); await quotes.SendAsync(id);
        await fx.As(Customer2); await Assert.ThrowsAsync<NotFoundException>(() => quotes.AcceptAsync(id));
        await fx.As(Customer1);
        var orderId = await quotes.AcceptAsync(id);
        await Assert.ThrowsAsync<AppException>(() => quotes.AcceptAsync(id));      // không tạo hai đơn
        await fx.As("giamdoc");
        Assert.Equal(200 * 2.9m * 26_300, (await fx.Get<ChargeService>().PnlAsync(orderId)).Revenue);
        Assert.Equal(OrderStatus.Requested, await StatusOf(orderId));
    }

    [Fact]
    public async Task Lo_quoc_te_tu_dat_cho_den_dong_lo()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var a = await NewOrderAsync("KH001", TransportMode.SeaFcl, 14000, 60, "CNSHA", "VNCLI", TradeDirection.Import, cont: 1);
        var b = await NewOrderAsync("KH002", TransportMode.SeaFcl, 9000, 40, "CNSHA", "VNCLI", TradeDirection.Import, cont: 1);
        var air = await NewOrderAsync("KH001", TransportMode.Air, 100, 1, "SGN", "NRT", TradeDirection.Export);
        await fx.As("chungtu");
        var svc = fx.Get<ShipmentService>();
        Shipment New() => new() { Mode = TransportMode.SeaFcl, Direction = TradeDirection.Import };
        async Task<Shipment> Ports(Shipment s) { s.OriginPortId = await fx.IdAsync<Location>(l => l.Code == "CNSHA"); s.DestPortId = await fx.IdAsync<Location>(l => l.Code == "VNCLI"); return s; }
        var ex = await Assert.ThrowsAsync<ValidationException>(async () => await svc.SaveAsync(await Ports(New()), [a, air]));
        Assert.Contains("khác phương thức", ex.Message);
        var id = await svc.SaveAsync(await Ports(New()), [a, b]);
        await Assert.ThrowsAsync<ValidationException>(async () => await svc.SaveAsync(await Ports(New()), [a]));   // đơn đã thuộc lô
        await Assert.ThrowsAsync<ValidationException>(() => svc.SaveContainerAsync(new ShipContainer { ShipmentId = id, Number = "CSQU3054384" }));
        await svc.SaveContainerAsync(new ShipContainer { ShipmentId = id, Number = "csqu 305438-3" });
        await Assert.ThrowsAsync<ValidationException>(() => svc.DepartAsync(id, DateTime.UtcNow.AddDays(-5)));   // chưa có số MBL
        var s = (await svc.GetAsync(id)).S; s.MasterNo = "smpl9990001"; await svc.SaveAsync(s, [a, b]);
        await svc.DepartAsync(id, DateTime.UtcNow.AddDays(-5));
        await Assert.ThrowsAsync<AppException>(() => svc.CancelAsync(id));
        await svc.ArriveAsync(id, DateTime.UtcNow.AddHours(-3));
        Assert.Equal(OrderStatus.InTransit, await StatusOf(a));

        await svc.DeclareAsync(new CustomsDeclaration { ShipmentId = id, OrderId = a, Number = "104412345678", DeclaredAt = DateTime.UtcNow.AddHours(-2) });
        var dec = (await svc.GetAsync(id)).Customs.Single().D;
        await Assert.ThrowsAsync<ValidationException>(() => svc.ClearAsync(dec.Id, DateTime.UtcNow));   // chưa phân luồng
        dec.Channel = CustomsChannel.Green; await svc.DeclareAsync(dec); await svc.ClearAsync(dec.Id, DateTime.UtcNow);

        // hàng nhập đã đến: xuất hiện ở điều phối với chặng cảng → giao
        await fx.As("dieuphoi");
        Assert.Equal(TripLeg.LastMile, (await fx.Get<TripService>().CandidatesAsync()).Single(c => c.OrderId == a).SuggestedLeg);

        // chi phí lô chia theo số container của hai đơn
        await fx.As("giamdoc");
        await fx.Get<ChargeService>().SaveAsync(new Charge { Side = ChargeSide.Cost, ShipmentId = id, PartnerId = await fx.IdAsync<Partner>(p => p.Code == "HT01"), Description = "Cước biển", Quantity = 1, UnitPrice = 1000, Currency = "USD" });
        Assert.Equal(13_150_000, (await fx.Get<ChargeService>().PnlAsync(a)).Cost);

        // chứng từ của lô nhiều khách không chia sẻ chung; đóng lô cần đủ chứng từ
        await fx.As("chungtu");
        var doc = (await svc.GetAsync(id)).Documents[0].D;
        await using (var ms = new MemoryStream([1, 2, 3])) await fx.Get<AttachmentService>().UploadAsync(EntityTypes.ShipmentDoc, doc.Id, ms, "inv.pdf", "application/pdf", 3);
        doc.Shared = true;
        await Assert.ThrowsAsync<ValidationException>(() => svc.SaveDocumentAsync(doc));
        await Assert.ThrowsAsync<AppException>(() => svc.CloseAsync(id));
        foreach (var d in (await svc.GetAsync(id)).Documents.Where(d => d.D.Required)) { d.D.Status = DocStatus.Received; await svc.SaveDocumentAsync(d.D); }
        await svc.CloseAsync(id);
    }

    [Fact]
    public async Task Bang_ke_thanh_toan_mot_phan_roi_du()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var o = await NewOrderAsync("KH002");
        await fx.As("ketoan");
        var charges = fx.Get<ChargeService>(); var svc = fx.Get<StatementService>();
        await charges.SaveAsync(new Charge { Side = ChargeSide.Revenue, OrderId = o, Description = "Cước", Quantity = 1, UnitPrice = 1_000_000, Currency = "VND", VatRate = 8 });
        var cust = await fx.IdAsync<Partner>(p => p.Code == "KH002");
        var c = (await charges.ListAsync(o, null)).Single();
        var id = await svc.CreateAsync(StatementKind.Receivable, cust, [c.Id], DateOnly.FromDateTime(DateTime.UtcNow), null);
        await Assert.ThrowsAsync<AppException>(() => svc.CreateAsync(StatementKind.Receivable, cust, [c.Id], DateOnly.FromDateTime(DateTime.UtcNow), null));   // không gom trùng
        await Assert.ThrowsAsync<AppException>(() => charges.DeleteAsync(c.Id));
        await fx.As(Customer2); await Assert.ThrowsAsync<NotFoundException>(() => svc.GetAsync(id));
        await fx.As("ketoan"); await svc.IssueAsync(id);
        Assert.Equal(1_080_000, (await svc.GetAsync(id)).S.Total);
        await Assert.ThrowsAsync<ValidationException>(() => svc.RecordPaymentAsync(id, 2_000_000, PaymentMethod.Cash, DateOnly.FromDateTime(DateTime.UtcNow), null));
        await svc.RecordPaymentAsync(id, 80_000, PaymentMethod.Cash, DateOnly.FromDateTime(DateTime.UtcNow), null);

        await fx.As(Customer1); await Assert.ThrowsAsync<NotFoundException>(() => svc.GetAsync(id));   // khách khác
        await fx.As(Customer2);
        var qr = await svc.QrAsync(id); Assert.Equal(1_000_000, qr!.Amount);
        await svc.ReportPaymentAsync(id, 1_000_000, "FT123");
        Assert.Equal(StatementStatus.PartiallyPaid, (await svc.GetAsync(id)).S.Status);   // chưa đối soát thì chưa trừ nợ
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.DecidePaymentAsync(Guid.NewGuid(), true, null));
        await fx.As("ketoan");
        var p = (await svc.GetAsync(id)).Payments.Single(x => x.Status == PaymentStatus.Pending);
        await svc.DecidePaymentAsync(p.Id, true, null);
        var s = (await svc.GetAsync(id)).S;
        Assert.Equal((StatementStatus.Paid, 0m), (s.Status, s.Remaining));
        await Assert.ThrowsAsync<AppException>(() => svc.CancelAsync(id));
    }

    [Fact]
    public async Task Vuot_han_muc_cong_no_phai_co_quyen_tai_chinh()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await using (var db = fx.Get<IAppDbFactory>().Create()) await db.Set<Partner>().Where(p => p.Code == "KH005").ExecuteUpdateAsync(x => x.SetProperty(p => p.CreditLimit, 1));
        var o = await NewOrderAsync("KH005", confirm: false);
        var svc = fx.Get<OrderService>();
        var ex = await Assert.ThrowsAsync<AppException>(() => svc.ConfirmAsync(o, overrideCredit: true));
        Assert.Contains("hạn mức", ex.Message);
        await fx.As("giamdoc");
        await svc.ConfirmAsync(o, overrideCredit: true);
        Assert.Equal(OrderStatus.Confirmed, await StatusOf(o));
    }

    [Fact]
    public async Task Bao_cao_khop_tong_va_tuoi_no_khop_bang_ke()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("giamdoc");
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var r = await fx.Get<ReportService>().MonthAsync(Period.Of(today.AddMonths(-1)));
        Assert.True(r.Delivered > 0);
        Assert.Equal(r.Revenue, r.ByMode.Sum(x => x.Revenue)); Assert.Equal(r.Cost, r.ByMode.Sum(x => x.Cost));
        Assert.Equal(r.Revenue, r.Trend[^1].Revenue);
        await using var db = fx.Get<IAppDbFactory>().Create();
        var left = await db.Set<Statement>().Where(s => s.Kind == StatementKind.Receivable && (s.Status == StatementStatus.Issued || s.Status == StatementStatus.PartiallyPaid)).SumAsync(s => s.Total - s.Paid);
        Assert.Equal(left, (await fx.Get<StatementService>().AgeingAsync(StatementKind.Receivable)).Sum(x => x.Total));
    }

    [Fact]
    public async Task Job_nen_chay_khong_loi_va_khong_nhac_trung()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        async Task RunAll() { using var scope = fx.Services.CreateScope(); foreach (var j in scope.ServiceProvider.GetServices<IScheduledJob>()) await j.RunAsync(default); }
        await RunAll();
        await using var db = fx.Get<IAppDbFactory>().Create();
        var n = await db.Set<Notification>().CountAsync(); Assert.True(n > 0);
        await RunAll();
        Assert.Equal(n, await db.Set<Notification>().CountAsync());
    }
}
