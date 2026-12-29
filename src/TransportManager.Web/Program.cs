using System.Security.Claims;
using System.Text.Json.Serialization;
using TransportManager.Infrastructure;
using TransportManager.Infrastructure.Persistence;
using TransportManager.Modules.Core.Application;
using TransportManager.SharedKernel;
using TransportManager.Web.Api;
using TransportManager.Web.Components;
using TransportManager.Web.Components.Shared;
using TransportManager.Web.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using MudBlazor;
using MudBlazor.Services;

// Định dạng ngày, số theo tiếng Việt (thứ trong tuần, dấu phân cách hàng nghìn)
var vi = new System.Globalization.CultureInfo("vi-VN");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = vi;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = vi;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
// Cho phép chạy như Windows Service (không ảnh hưởng khi chạy bình thường / Docker)
builder.Host.UseWindowsService(o => o.ServiceName = "TransportManager");

// ---------- Hạ tầng + phân hệ ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<CurrentUser>());
builder.Services.AddScoped<CircuitHandler, UserCircuitHandler>();
builder.Services.AddTransportManager(config, runJobs: config.GetValue("Jobs:Enabled", true));
builder.Services.AddMemoryCache();
builder.Services.AddScoped<CookieValidator>();

// ---------- Xác thực: cookie cho web, JWT cho app mobile ----------
var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
{
    if (!builder.Environment.IsDevelopment()) throw new InvalidOperationException("Cấu hình Jwt:Key (≥ 32 ký tự) trước khi chạy môi trường thật.");
    jwt.Key = "dev-only-key-change-me-0123456789abcdef";
}
builder.Services.Configure<JwtOptions>(o => { o.Issuer = jwt.Issuer; o.Audience = jwt.Audience; o.Key = jwt.Key; o.AccessTokenHours = jwt.AccessTokenHours; });
builder.Services.AddSingleton<JwtTokenService>();

builder.Services.AddAuthentication(o =>
    {
        o.DefaultScheme = "smart";
        o.DefaultChallengeScheme = "smart";
    })
    .AddPolicyScheme("smart", "Cookie hoặc JWT", o => o.ForwardDefaultSelector = ctx =>
        ctx.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || IsTokenDownload(ctx.Request)
            ? JwtBearerDefaults.AuthenticationScheme : CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/login";
        o.AccessDeniedPath = "/access-denied";
        o.Cookie.Name = "qlvc.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(10);
        o.SlidingExpiration = true;
        o.Events.OnValidatePrincipal = ctx => ctx.HttpContext.RequestServices.GetRequiredService<CookieValidator>().ValidateAsync(ctx);
        // API gọi bằng cookie: trả 401/403 thay vì chuyển hướng trang đăng nhập
        o.Events.OnRedirectToLogin = ctx => { if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.StatusCode = 401; else ctx.Response.Redirect(ctx.RedirectUri); return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.StatusCode = 403; else ctx.Response.Redirect(ctx.RedirectUri); return Task.CompletedTask; };
    })
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = JwtTokenService.Validation(jwt);
        o.Events = new JwtBearerEvents
        {
            // App mobile mở file bằng trình duyệt/ứng dụng ngoài: cho phép token trên query, CHỈ với đường dẫn tải file
            OnMessageReceived = ctx =>
            {
                if (IsTokenDownload(ctx.Request)) ctx.Token = ctx.Request.Query["access_token"];
                return Task.CompletedTask;
            },
            OnTokenValidated = async ctx =>
            {
                // tài khoản bị khoá / đổi mật khẩu: token cũ hết hiệu lực
                var uid = ctx.Principal?.FindFirst(ClaimNames.UserId)?.Value;
                var stamp = ctx.Principal?.FindFirst(ClaimNames.Stamp)?.Value;
                var session = Guid.TryParse(uid, out var g) ? await ctx.HttpContext.RequestServices.GetRequiredService<AuthService>().GetSessionAsync(g) : null;
                if (session is null || session.SecurityStamp.ToString() != stamp) ctx.Fail("Phiên đăng nhập đã hết hiệu lực.");
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

// ---------- Blazor + MudBlazor ----------
builder.Services.AddRazorComponents().AddInteractiveServerComponents(o => o.DetailedErrors = builder.Environment.IsDevelopment());
builder.Services.AddMudServices(c =>
{
    c.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
    c.SnackbarConfiguration.VisibleStateDuration = 4000;
});
builder.Services.AddScoped<UiState>();
builder.Services.AddScoped<UiPrefs>();

// ---------- API ----------
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
});
builder.Services.AddCors(o => o.AddPolicy("mobile", p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

// ---------- Khởi tạo database ----------
using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<DataSeeder>().RunAsync();

app.UseForwardedHeaders();
// Ngôn ngữ giao diện: tiếng Việt (mặc định) hoặc tiếng Anh, lưu ở cookie. Ngày, số, tên thứ đổi theo; chữ giao diện dịch bằng wwwroot/i18n/en.json
app.UseRequestLocalization(Languages.Options());
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseMiddleware<ApiExceptionMiddleware>();
var appTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
appTypes.Mappings[".apk"] = "application/vnd.android.package-archive";
appTypes.Mappings[".symbols"] = "text/plain";
app.UseWhen(c => c.Request.Path.StartsWithSegments("/app", out var rest) && rest.HasValue && rest != "/" && rest != "/index.html", b => b.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = appTypes,
    // tên file của Flutter không có mã băm: luôn hỏi lại máy chủ để nhận bản mới sau khi cập nhật
    OnPrepareResponse = x => x.Context.Response.Headers.CacheControl = "no-cache"
}));
app.UseCors("mobile");
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
// App Flutter bản web: đặt trong wwwroot/app khi build Docker (không có thì /app trả 404)
app.MapGet("/app", (IWebHostEnvironment env, HttpContext ctx) => ctx.Request.Path.Value!.EndsWith('/') ? AppIndex(env, ctx) : Results.Redirect("/app/")).AllowAnonymous();
app.MapGet("/app/index.html", AppIndex).AllowAnonymous();
app.MapOpenApi("/api/openapi/{documentName}.json");
app.MapAccountEndpoints();
app.MapReportEndpoints();
app.MapLanguageEndpoint();
app.MapApi();
app.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

public partial class Program
{
    private static IResult AppIndex(IWebHostEnvironment env, HttpContext ctx)
    {
        var f = Path.Combine(env.WebRootPath, "app", "index.html");
        ctx.Response.Headers.CacheControl = "no-cache";
        return File.Exists(f) ? Results.File(f, "text/html; charset=utf-8") : Results.NotFound("App chưa được build trong bản cài này.");
    }
    private static bool IsTokenDownload(HttpRequest r) =>
        HttpMethods.IsGet(r.Method) && r.Query.ContainsKey("access_token") &&
        r.Path.StartsWithSegments("/files");
}
