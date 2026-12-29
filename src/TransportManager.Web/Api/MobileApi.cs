using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Finance;
using TransportManager.Modules.Fleet;
using TransportManager.Modules.Forwarding;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using TransportManager.Web.Security;
using QRCoder;

namespace TransportManager.Web.Api;

public sealed record LoginRequest(string UserName, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record NewOrderRequest(TransportMode Mode, TradeDirection Direction, Guid? OriginId, string? PickupAddress, string? PickupContact, string? PickupPhone, DateTime? PickupAt, Guid? DestinationId, string? DeliveryAddress,
    string? ConsigneeName, string? ConsigneePhone, DateTime? DeliveryDue, string CargoDescription, int Packages, decimal GrossKg, decimal Cbm, int Containers, string? ContainerType, string? CustomerRef, string? Note);
public sealed record ReasonRequest(string? Reason);
public sealed record ReportPaymentRequest(decimal Amount, string? Reference);
public sealed record StartTripRequest(int? Odometer, double? Lat, double? Lng);
public sealed record OdometerRequest(int Km);
public sealed record PositionRequest(double Lat, double Lng);
public sealed record StopRequest(double? Lat, double? Lng, string? ReceiverName, string? Reason, string? Note);
public sealed record ExpenseRequest(Guid? TypeId, decimal Amount, string? Note);
public sealed record FuelRequest(decimal Liters, decimal Amount, int OdometerKm, string? Station);
public sealed record PlanRequest(List<TripOrderInput> Orders, Guid? VehicleId, Guid? DriverId, DateTime PlannedStart, DateTime PlannedEnd, string? Note);
public sealed record DecideRequest(bool Approve, string? Reason);

/// <summary>REST API /api/v1 cho app (Flutter, JWT Bearer): tài xế, khách hàng, quản lý. Tài liệu OpenAPI: /api/openapi/v1.json</summary>
public static class MobileApi
{
    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1");

        // ---------------- Chung ----------------
        api.MapPost("/auth/login", async (LoginRequest r, AuthService auth, JwtTokenService jwt) =>
        {
            var name = (r.UserName ?? "").Trim();
            // tài xế, khách đăng nhập bằng số điện thoại: chuẩn hoá +84 / khoảng trắng
            var u = await auth.LoginAsync(name.Any(char.IsLetter) ? name : TextUtil.Phone(name) ?? name, r.Password, webOnlyStaff: false);
            var (token, exp) = jwt.Create(u);
            return Results.Ok(new { token, expiresAt = exp, user = UserInfo(u) });
        }).AllowAnonymous().WithTags("Chung");
        api.MapGet("/track/{code}", async (string code, OrderService s) => await s.TrackAsync(code) is { } t ? Results.Ok(t) : Results.Json(new { message = "Không tìm thấy mã tra cứu này." }, statusCode: 404)).AllowAnonymous().WithTags("Chung");

        var g = api.MapGroup("").RequireAuthorization().WithTags("Chung");
        // Đăng xuất trên app: token JWT tự hết hạn, máy chủ chỉ ghi nhật ký
        g.MapPost("/auth/logout", async (ICurrentUser me, IActivityLog log) => { await log.LogAsync(AuditActions.Logout, AuthService.SessionEntity, me.UserId.ToString(), new { channel = "app" }); return Results.NoContent(); });
        g.MapGet("/me", async (ICurrentUser me, AuthService auth) => UserInfo(await auth.GetSessionAsync(me.RequireUserId()) ?? throw new NotFoundException("tài khoản")));
        g.MapPost("/me/password", async (ChangePasswordRequest r, ICurrentUser me, AuthService auth) => { await auth.ChangePasswordAsync(me.RequireUserId(), r.CurrentPassword, r.NewPassword); return Results.Ok(new { message = "Đã đổi mật khẩu. Vui lòng đăng nhập lại." }); });
        g.MapGet("/notifications", (MyNotifications n, bool? unreadOnly, int? page) => n.ListAsync(unreadOnly == true, page ?? 1));
        g.MapGet("/notifications/unread-count", async (MyNotifications n) => new { count = await n.UnreadCountAsync() });
        g.MapPost("/notifications/{id:guid}/read", async (Guid id, MyNotifications n) => { await n.MarkReadAsync(id); return Results.NoContent(); });
        g.MapPost("/notifications/read-all", async (MyNotifications n) => { await n.MarkReadAsync(null); return Results.NoContent(); });
        g.MapGet("/catalog/{category}", (CatalogCategory category, CatalogService c) => c.ItemsAsync(category, activeOnly: true));
        g.MapGet("/locations", (LocationService s) => s.OptionsAsync());
        g.MapGet("/company", async (CompanyService s) => { var c = await s.GetAsync(); return new { c.Name, c.Hotline, c.Email, c.Address }; });

        // ---------------- Khách hàng ----------------
        var c = api.MapGroup("/customer").RequireAuthorization().WithTags("Khách hàng").AddEndpointFilter(Only(m => m.IsCustomer, "API dành cho tài khoản khách hàng."));
        c.MapGet("/home", async (OrderService o, QuotationService q, StatementService st, CancellationToken ct) =>
        {
            var open = await o.MyOrdersAsync(null, true, 1, 20, ct);
            var quotes = await q.ListAsync(null, QuoteStatus.Sent, 1, 20, ct);
            var bills = (await st.ListAsync(StatementKind.Receivable, null, false, null, 1, 200, ct)).Items.Where(x => x.Remaining > 0).ToList();
            return new { openOrders = open.Total, waitingQuotes = quotes.Total, outstanding = bills.Sum(b => b.Remaining), overdue = bills.Where(b => b.Overdue).Sum(b => b.Remaining), orders = open.Items.Take(5) };
        });
        c.MapGet("/orders", (OrderService s, string? search, bool? open, int? page) => s.MyOrdersAsync(search, open == true, page ?? 1));
        c.MapPost("/orders", async (NewOrderRequest r, OrderService s) => new
        {
            id = await s.SaveAsync(new OrderEdit
            {
                Mode = r.Mode, Direction = r.Direction, OriginId = r.OriginId, PickupAddress = r.PickupAddress, PickupContact = r.PickupContact, PickupPhone = r.PickupPhone, PickupAt = Utc(r.PickupAt), DestinationId = r.DestinationId, DeliveryAddress = r.DeliveryAddress,
                ConsigneeName = r.ConsigneeName, ConsigneePhone = r.ConsigneePhone, DeliveryDue = Utc(r.DeliveryDue), CargoDescription = r.CargoDescription, Packages = r.Packages, GrossKg = r.GrossKg, Cbm = r.Cbm, Containers = r.Containers, ContainerType = r.ContainerType, CustomerRef = r.CustomerRef, Note = r.Note
            })
        });
        c.MapGet("/orders/{id:guid}", async (Guid id, OrderService s, TripService t, ShipmentService sh, AttachmentService a) =>
        {
            var d = await s.GetAsync(id); var o = d.Order;
            var stops = await t.ForOrderAsync(id);
            var pod = new List<object>();
            foreach (var x in stops.Where(x => x is { Kind: StopKind.Delivery, IsFinal: true, Status: StopStatus.Done })) pod.AddRange((await a.ListAsync(EntityTypes.TripStop, x.StopId)).Select(f => new { f.Id, f.FileName, f.Category }));
            return new
            {
                o.Id, o.Code, o.TrackingCode, o.CustomerRef, o.Mode, modeName = SalesText.Mode(o.Mode), o.Direction, o.Status, statusName = SalesText.Status(o.Status), from = d.OriginName ?? o.PickupAddress, to = d.DestinationName ?? o.DeliveryAddress, o.PickupAddress, o.DeliveryAddress, o.ConsigneeName, o.ConsigneePhone,
                o.PickupAt, o.DeliveryDue, o.DeliveredAt, o.CargoDescription, o.Packages, o.GrossKg, o.Cbm, o.Containers, o.ContainerType, o.ChargeableQty, unit = Chargeable.Unit(o.Mode), d.Late, o.CancelReason, milestones = d.Milestones,
                stops = stops.Select(x => new { x.TripCode, x.Plate, x.DriverName, x.DriverPhone, kind = x.Kind, x.Status, statusName = TripService.StopName(x.Status), x.Place, x.DoneAt, x.ReceiverName, x.TripLat, x.TripLng, x.PositionAt }),
                shipment = SalesText.IsInternational(o.Mode) ? await sh.ForOrderAsync(id) : null, pod, files = await a.ListAsync(EntityTypes.Order, id)
            };
        });
        c.MapPost("/orders/{id:guid}/cancel", async (Guid id, ReasonRequest r, OrderService s) => { await s.CancelAsync(id, string.IsNullOrWhiteSpace(r.Reason) ? "Khách hàng huỷ" : r.Reason); return Results.NoContent(); });
        c.MapGet("/quotes", (QuotationService s, int? page) => s.ListAsync(null, null, page ?? 1));
        c.MapGet("/quotes/{id:guid}", async (Guid id, QuotationService s) =>
        {
            var d = await s.GetAsync(id); var q = d.Quote;
            return new { q.Id, q.Code, modeName = SalesText.Mode(q.Mode), q.Mode, from = d.OriginName, to = d.DestinationName, q.CargoDescription, q.GrossKg, q.Cbm, q.Containers, q.ContainerType, q.ChargeableQty, unit = Chargeable.Unit(q.Mode), q.ValidUntil, q.TransitDays, q.Status, statusName = SalesText.Quote(q.Status), q.Terms, q.TotalVnd, q.OrderId,
                lines = q.Lines.Select(l => new { l.Description, l.Quantity, l.Unit, l.UnitPrice, l.Currency, l.ExchangeRate, l.VatRate, l.AmountVnd, l.VatVnd }) };
        });
        c.MapPost("/quotes/{id:guid}/accept", async (Guid id, QuotationService s) => new { orderId = await s.AcceptAsync(id) });
        c.MapPost("/quotes/{id:guid}/reject", async (Guid id, ReasonRequest r, QuotationService s) => { await s.RejectAsync(id, r.Reason); return Results.NoContent(); });
        c.MapGet("/statements", (StatementService s, int? page) => s.ListAsync(StatementKind.Receivable, null, false, null, page ?? 1));
        c.MapGet("/statements/{id:guid}", async (Guid id, StatementService s) =>
        {
            var d = await s.GetAsync(id); var x = d.S;
            return new { x.Id, x.Code, x.Date, x.DueDate, x.Total, x.Vat, x.Paid, x.Remaining, x.Status, statusName = StatementService.StatusName(x.Status), d.Overdue, x.ExternalInvoiceNo, lines = d.Lines, payments = d.Payments, qr = await s.QrAsync(id) };
        });
        c.MapGet("/statements/{id:guid}/qr.png", async (Guid id, StatementService s) => await s.QrAsync(id) is { } qr ? Results.File(QrPng(qr.Payload), "image/png") : Results.NotFound());
        c.MapPost("/statements/{id:guid}/report-payment", async (Guid id, ReportPaymentRequest r, StatementService s) => { await s.ReportPaymentAsync(id, r.Amount, r.Reference); return Results.Ok(new { message = "Đã gửi. Bảng kê cập nhật khi kế toán xác nhận." }); });

        // ---------------- Tài xế ----------------
        var d = api.MapGroup("/driver").RequireAuthorization().WithTags("Tài xế").AddEndpointFilter(Only(m => m.IsDriver, "API dành cho tài khoản tài xế."));
        d.MapGet("/trips", (TripService s, bool? done, int? page) => s.MyTripsAsync(done != true, page ?? 1));
        d.MapGet("/trips/{id:guid}", async (Guid id, TripService s) => TripInfo(await s.GetAsync(id)));
        d.MapPost("/trips/{id:guid}/start", async (Guid id, StartTripRequest r, TripService s) => { await s.StartAsync(id, r.Odometer, r.Lat, r.Lng); return Results.NoContent(); });
        d.MapPost("/trips/{id:guid}/odometer", async (Guid id, OdometerRequest r, TripService s) => { await s.SetEndOdometerAsync(id, r.Km); return Results.NoContent(); });
        d.MapPost("/trips/{id:guid}/position", async (Guid id, PositionRequest r, TripService s) => { await s.PositionAsync(id, r.Lat, r.Lng); return Results.NoContent(); });
        d.MapPost("/stops/{id:guid}/arrive", async (Guid id, StopRequest r, TripService s) => { await s.ArriveAsync(id, Act(r)); return Results.NoContent(); });
        d.MapPost("/stops/{id:guid}/complete", async (Guid id, StopRequest r, TripService s) => { await s.CompleteStopAsync(id, Act(r)); return Results.NoContent(); });
        d.MapPost("/stops/{id:guid}/fail", async (Guid id, StopRequest r, TripService s) => { await s.FailStopAsync(id, Act(r)); return Results.NoContent(); });
        d.MapGet("/stops/{id:guid}/photos", (Guid id, AttachmentService a) => a.ListAsync(EntityTypes.TripStop, id));
        d.MapPost("/stops/{id:guid}/photos", (Guid id, IFormFile file, string? kind, AttachmentService a) => Upload(a, EntityTypes.TripStop, id, file, kind == "signature" ? "signature" : "photo")).DisableAntiforgery();
        d.MapPost("/trips/{id:guid}/expenses", async (Guid id, ExpenseRequest r, TripService s) => new { id = await s.AddExpenseAsync(id, r.TypeId, r.Amount, r.Note) });
        d.MapPost("/expenses/{id:guid}/photos", (Guid id, IFormFile file, AttachmentService a) => Upload(a, EntityTypes.Expense, id, file, "photo")).DisableAntiforgery();
        d.MapPost("/trips/{id:guid}/fuel", async (Guid id, FuelRequest r, FleetService s, IClock clock) => { await s.AddFuelAsync(new FuelLog { TripId = id, At = clock.UtcNow, Liters = r.Liters, Amount = r.Amount, OdometerKm = r.OdometerKm, Station = r.Station }); return Results.NoContent(); });

        // ---------------- Quản lý / điều phối (nhân viên) ----------------
        var m = api.MapGroup("/manager").RequireAuthorization().WithTags("Quản lý").AddEndpointFilter(Only(u => u.IsStaff(), "API dành cho nhân viên."));
        m.MapGet("/snapshot", (ReportService s, CancellationToken ct) => s.SnapshotAsync(ct));
        m.MapGet("/candidates", (TripService s) => s.CandidatesAsync());
        m.MapGet("/resources", async (DateTime from, DateTime to, FleetService s) => { var (v, dr) = await s.OptionsAsync(from.ToUniversalTime(), to.ToUniversalTime()); return new { vehicles = v, drivers = dr }; });
        m.MapPost("/trips", async (PlanRequest r, TripService s) => new { id = await s.SaveAsync(new TripEdit { Orders = r.Orders, VehicleId = r.VehicleId, DriverId = r.DriverId, PlannedStart = Utc(r.PlannedStart)!.Value, PlannedEnd = Utc(r.PlannedEnd)!.Value, Note = r.Note }) });
        m.MapGet("/trips", (TripService s, bool? open, string? search, int? page) => s.ListAsync(null, null, open == true, search, page ?? 1));
        m.MapGet("/trips/{id:guid}", async (Guid id, TripService s) => TripInfo(await s.GetAsync(id)));
        m.MapGet("/expenses", (TripService s, int? page) => s.ExpensesAsync(ExpenseStatus.Pending, page ?? 1));
        m.MapPost("/expenses/{id:guid}/decide", async (Guid id, DecideRequest r, TripService s) => { await s.DecideExpenseAsync(id, r.Approve, r.Reason); return Results.NoContent(); });
        m.MapGet("/orders", (OrderService s, string? search, bool? late, bool? requested, int? page) => s.ListAsync(search, requested == true ? OrderStatus.Requested : null, search is null && requested != true, null, null, null, late == true, page ?? 1));
        m.MapPost("/orders/{id:guid}/confirm", async (Guid id, OrderService s) => { await s.ConfirmAsync(id); return Results.NoContent(); });
    }

    private static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> Only(Func<ICurrentUser, bool> ok, string message) =>
        async (ctx, next) => ok(ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>()) ? await next(ctx) : Results.Json(new { message }, statusCode: 403);

    private static object UserInfo(SessionUser u) => new { u.Id, u.UserName, u.FullName, u.Email, u.Phone, u.MustChangePassword, kind = u.Kind, permissions = u.Permissions };
    private static DateTime? Utc(DateTime? d) => d?.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d.Value, DateTimeKind.Utc) : d?.ToUniversalTime();
    private static StopAction Act(StopRequest r) => new(r.Lat, r.Lng, r.ReceiverName, r.Reason, r.Note);
    private static object TripInfo(TripDetail d) => new
    {
        d.Trip.Id, d.Trip.Code, d.Trip.Status, statusName = TripService.StatusName(d.Trip.Status), d.Trip.PlannedStart, d.Trip.PlannedEnd, d.Trip.StartedAt, d.Trip.CompletedAt, d.Trip.StartOdometer, d.Trip.EndOdometer, d.Trip.Note, d.Plate, d.VehicleType, ownVehicle = d.Trip.VehicleId is not null, d.DriverName, d.DriverPhone, d.CarrierName,
        d.GrossKg, d.Cbm, d.Warnings, d.Trip.LastLat, d.Trip.LastLng, d.Trip.LastPositionAt, d.Stops, d.Expenses
    };
    private static async Task<object> Upload(AttachmentService a, string type, Guid id, IFormFile file, string category)
    {
        if (!(file.ContentType ?? "").StartsWith("image/")) throw new ValidationException("Chỉ gửi ảnh.");
        await using var st = file.OpenReadStream();
        return new { id = await a.UploadAsync(type, id, st, file.FileName, file.ContentType, file.Length, category) };
    }

    public static byte[] QrPng(string text, int pixelsPerModule = 10)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }

    public static string QrDataUri(string text) => "data:image/png;base64," + Convert.ToBase64String(QrPng(text, 8));
}
