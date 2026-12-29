using System.Security.Claims;
using TransportManager.Modules.Core.Application;
using TransportManager.SharedKernel;
using TransportManager.Web.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace TransportManager.Web.Api;

/// <summary>Đổi lỗi nghiệp vụ thành JSON {message} cho API (400/403/404).</summary>
public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try { await next(ctx); }
        catch (AppException ex) when (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/files"))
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

        app.MapPost("/account/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/login");
        });
        app.MapGet("/account/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/login");
        });

        // Tải file đính kèm (cookie hoặc JWT)
        app.MapGet("/files/{id:guid}", async (Guid id, AttachmentService files, bool? inline) =>
        {
            var (meta, stream) = await files.OpenAsync(id);
            return Results.File(stream, meta.ContentType, inline == true ? null : meta.FileName, enableRangeProcessing: true);
        }).RequireAuthorization();
    }
}
