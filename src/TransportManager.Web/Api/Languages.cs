using System.Globalization;
using Microsoft.AspNetCore.Localization;

namespace TransportManager.Web.Api;

/// <summary>
/// Ngôn ngữ giao diện. Văn hoá vi-VN (mặc định) hoặc en-GB (ngày dd/MM/yyyy, số 1,234), chọn bằng cookie.
/// Phiên Blazor nhận văn hoá của request mở phiên, nên đổi ngôn ngữ thì tải lại trang.
/// </summary>
public static class Languages
{
    public const string Vi = "vi", En = "en";
    public static readonly CultureInfo ViCulture = new("vi-VN"), EnCulture = new("en-GB");

    public static RequestLocalizationOptions Options()
    {
        var o = new RequestLocalizationOptions
        {
            DefaultRequestCulture = new RequestCulture(ViCulture),
            SupportedCultures = [ViCulture, EnCulture],
            SupportedUICultures = [ViCulture, EnCulture],
        };
        // chỉ theo cookie (không theo ngôn ngữ trình duyệt): mặc định luôn tiếng Việt
        o.RequestCultureProviders = [new CookieRequestCultureProvider()];
        return o;
    }

    public static string Current => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == En ? En : Vi;

    /// <summary>GET /culture?c=en&amp;r=/duong-dan: đặt cookie ngôn ngữ rồi quay lại trang.</summary>
    public static void MapLanguageEndpoint(this WebApplication app)
    {
        app.MapGet("/culture", (string? c, string? r, HttpContext http) =>
        {
            var culture = c == En ? EnCulture : ViCulture;
            http.Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName, CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
                new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = false, SameSite = SameSiteMode.Lax, IsEssential = true });
            var back = string.IsNullOrEmpty(r) || !r.StartsWith('/') || r.StartsWith("//") ? "/" : r;
            return Results.Redirect(back);
        }).AllowAnonymous();
    }
}
