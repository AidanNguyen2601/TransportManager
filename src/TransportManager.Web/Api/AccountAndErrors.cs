using System.Security.Claims;
using TransportManager.Modules.Core.Application;
using TransportManager.SharedKernel;
using TransportManager.Web.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace TransportManager.Web.Api;

/// <summary>Đổi lỗi nghiệp vụ thành JSON {message} cho API (400/403/404).</summary>
public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try { await next(ctx); }
        catch (AppException ex) when (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/files") || ctx.Request.Path.StartsWithSegments("/export"))
        {
            ctx.Response.StatusCode = ex switch { NotFoundException => 404, ForbiddenException => 403, _ => 400 };
            await ctx.Response.WriteAsJsonAsync(new { message = ex.Message, errors = (ex as ValidationException)?.Errors });
        }
        catch (Exception ex) when (ctx.Request.Path.StartsWithSegments("/api") && !ctx.Response.HasStarted)
        {
            log.LogError(ex, "Lỗi API {Path}", ctx.Request.Path);
            ctx.Response.StatusCode = 500;
            await ctx.Response.WriteAsJsonAsync(new { message = "Lỗi hệ thống, vui lòng thử lại sau." });
        }
    }
}

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        // Form đăng nhập (trang /login render tĩnh, POST về đây)
        app.MapPost("/account/login", async ([FromForm] string userName, [FromForm] string password, [FromForm] string? returnUrl,
            AuthService auth, HttpContext http) =>
        {
            var back = string.IsNullOrEmpty(returnUrl) || !returnUrl.StartsWith('/') || returnUrl.StartsWith("//") ? "/" : returnUrl;
            try
            {
                var u = await auth.LoginAsync(userName, password, webOnlyStaff: true);
                var identity = new ClaimsIdentity(Principals.ClaimsOf(u), CookieAuthenticationDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
                await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
                return Results.Redirect(u.MustChangePassword ? "/profile?changePassword=1" : back);
            }
            catch (AppException ex)
            {
                return Results.Redirect($"/login?error={Uri.EscapeDataString(ex.Message)}&returnUrl={Uri.EscapeDataString(back)}");
            }
        }).DisableAntiforgery().AllowAnonymous();

        app.MapPost("/account/logout", Logout);
        app.MapGet("/account/logout", Logout);

        // Tải file đính kèm (cookie hoặc JWT). Tải về: ghi mỗi lần. Xem trên trình duyệt: ghi một lần mỗi người mỗi file trong 10 phút.
        app.MapGet("/files/{id:guid}", async (Guid id, AttachmentService files, IActivityLog log, ICurrentUser me, IMemoryCache cache, HttpContext http, bool? inline) =>
        {
            var (meta, stream) = await files.OpenAsync(id);
            var view = inline == true;
            if (ShouldLogFile(view, http.Request.Headers.Range.ToString(), $"fileview:{me.UserId}:{meta.Id}", cache))
                await log.LogAsync(view ? AuditActions.View : AuditActions.Download, "Attachment", meta.Id.ToString(), new { file = meta.FileName, owner = meta.OwnerType, ownerId = meta.OwnerId });
            return Results.File(stream, meta.ContentType, view ? null : meta.FileName, enableRangeProcessing: true);
        }).RequireAuthorization();
    }

    public static readonly TimeSpan ViewLogWindow = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Có ghi nhật ký lượt mở file không. Bỏ qua các yêu cầu tải tiếp từng đoạn (Range không bắt đầu từ 0: trình duyệt xem PDF, video)
    /// và lượt xem lặp lại của cùng người, cùng file trong 10 phút (ảnh hiện lại mỗi lần vẽ trang).
    /// </summary>
    public static bool ShouldLogFile(bool view, string? range, string viewKey, IMemoryCache cache)
    {
        if (!string.IsNullOrEmpty(range) && !range.Replace(" ", "").StartsWith("bytes=0-", StringComparison.OrdinalIgnoreCase)) return false;
        if (!view) return true;
        if (cache.TryGetValue(viewKey, out _)) return false;
        cache.Set(viewKey, true, ViewLogWindow);
        return true;
    }

    private static async Task<IResult> Logout(HttpContext http, ICurrentUser me, IActivityLog log)
    {
        if (me.IsAuthenticated) await log.LogAsync(AuditActions.Logout, AuthService.SessionEntity, me.UserId.ToString(), new { channel = "web" });
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.Redirect("/login");
    }
}
