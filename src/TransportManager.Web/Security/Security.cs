using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace TransportManager.Web.Security;

public static class ClaimNames
{
    public const string UserId = "uid";
    public const string Department = "dept";
    public const string Permission = "perm";
    public const string Stamp = "stamp";
    public const string FullName = "fullname";
    public const string Kind = "kind";            // staff | customer | driver
    public const string Partner = "partner";      // công ty khách hàng của tài khoản app
    public const string Driver = "driver";        // hồ sơ tài xế của tài khoản app
    public const string Scope = "scope";          // phạm vi dữ liệu kinh doanh (DataScope)
}

public static class Principals
{
    public static List<Claim> ClaimsOf(SessionUser u)
    {
        var claims = new List<Claim>
        {
            new(ClaimNames.UserId, u.Id.ToString()),
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.UserName),
            new(ClaimNames.FullName, u.FullName),
            new(ClaimNames.Stamp, u.SecurityStamp.ToString()),
        };
        if (u.DepartmentId is { } d) claims.Add(new(ClaimNames.Department, d.ToString()));
        claims.AddRange(u.Permissions.Select(p => new Claim(ClaimNames.Permission, p)));
        claims.Add(new(ClaimNames.Scope, ((int)u.Scope).ToString()));
        claims.Add(new(ClaimNames.Kind, u.Kind switch { UserKind.Customer => "customer", UserKind.Driver => "driver", _ => "staff" }));
        if (u is { Kind: UserKind.Customer, PartnerId: { } p }) claims.Add(new(ClaimNames.Partner, p.ToString()));
        if (u is { Kind: UserKind.Driver, DriverId: { } dr }) claims.Add(new(ClaimNames.Driver, dr.ToString()));
        return claims;
    }
}

/// <summary>
/// Người dùng hiện tại. Request HTTP (API, trang tĩnh): lấy từ HttpContext.
/// Phiên Blazor Server: HttpContext không còn, CircuitHandler gán Principal khi mở phiên.
/// </summary>
public sealed class CurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    private ClaimsPrincipal? _circuitPrincipal;
    private HashSet<string>? _perms;

    private string? _circuitIp;

    public void SetPrincipal(ClaimsPrincipal principal) { _circuitPrincipal = principal; _perms = null; }
    /// <summary>Phiên Blazor không có HttpContext: IP lấy từ request đầu tiên (App.razor).</summary>
    public void SetIp(string? ip) { if (!string.IsNullOrWhiteSpace(ip)) _circuitIp = ip; }
    public string? IpAddress => _circuitIp ?? IpOf(http.HttpContext);
    public static string? IpOf(HttpContext? ctx) => ctx?.Connection.RemoteIpAddress is { } a ? (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).ToString() : null;

    private ClaimsPrincipal? P => _circuitPrincipal ?? http.HttpContext?.User;

    public Guid? UserId => Guid.TryParse(P?.FindFirst(ClaimNames.UserId)?.Value, out var g) ? g : null;
    public string? UserName => P?.Identity?.Name;
    public string? FullName => P?.FindFirst(ClaimNames.FullName)?.Value;
    public Guid? DepartmentId => Guid.TryParse(P?.FindFirst(ClaimNames.Department)?.Value, out var g) ? g : null;
    public bool IsAuthenticated => P?.Identity?.IsAuthenticated == true && UserId != null;
    public IReadOnlySet<string> Permissions => _perms ??= P?.FindAll(ClaimNames.Permission).Select(c => c.Value).ToHashSet() ?? [];
    public bool HasPermission(string permission) => IsAuthenticated && Permissions.Contains(permission);
    private string? Kind => IsAuthenticated ? P?.FindFirst(ClaimNames.Kind)?.Value : null;
    public bool IsCustomer => Kind == "customer";
    public bool IsDriver => Kind == "driver";
    public Guid? PartnerId => IsCustomer && Guid.TryParse(P?.FindFirst(ClaimNames.Partner)?.Value, out var g) ? g : null;
    public Guid? DriverId => IsDriver && Guid.TryParse(P?.FindFirst(ClaimNames.Driver)?.Value, out var g) ? g : null;
    /// <summary>Thiếu claim (phiên cũ trước khi có phạm vi): hẹp nhất cho an toàn, đăng nhập lại sẽ có đúng phạm vi.</summary>
    public DataScope Scope => int.TryParse(P?.FindFirst(ClaimNames.Scope)?.Value, out var s) && Enum.IsDefined((DataScope)s) ? (DataScope)s : DataScope.Own;
}

public sealed class UserCircuitHandler(AuthenticationStateProvider asp, ICurrentUser user) : CircuitHandler, IDisposable
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken ct)
    {
        asp.AuthenticationStateChanged += OnChanged;
        return Apply(asp.GetAuthenticationStateAsync());
    }

    private void OnChanged(Task<AuthenticationState> task) => _ = Apply(task);

    private async Task Apply(Task<AuthenticationState> task)
    {
        var state = await task;
        if (user is CurrentUser cu) cu.SetPrincipal(state.User);
    }

    public void Dispose() => asp.AuthenticationStateChanged -= OnChanged;
}

/// <summary>Kiểm tra phiên cookie còn hợp lệ (tài khoản bị khoá / đổi mật khẩu → đăng xuất). Có cache 1 phút.</summary>
public sealed class CookieValidator(AuthService auth, IMemoryCache cache)
{
    public async Task ValidateAsync(CookieValidatePrincipalContext ctx)
    {
        var p = ctx.Principal;
        if (!Guid.TryParse(p?.FindFirst(ClaimNames.UserId)?.Value, out var uid)) { ctx.RejectPrincipal(); return; }
        var stamp = p!.FindFirst(ClaimNames.Stamp)?.Value;
        var current = await cache.GetOrCreateAsync($"stamp:{uid}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return (await auth.GetSessionAsync(uid))?.SecurityStamp.ToString();
        });
        if (current is null || current != stamp) ctx.RejectPrincipal();
    }
}

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "TransportManager";
    public string Audience { get; set; } = "TransportManager.Mobile";
    /// <summary>Khoá bí mật ≥ 32 ký tự. BẮT BUỘC đổi khi triển khai (biến môi trường Jwt__Key).</summary>
    public string Key { get; set; } = "";
    public int AccessTokenHours { get; set; } = 12;
}

public sealed class JwtTokenService(IOptions<JwtOptions> opt)
{
    public (string Token, DateTime ExpiresAt) Create(SessionUser u)
    {
        var o = opt.Value;
        var expires = DateTime.UtcNow.AddHours(o.AccessTokenHours);
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Key)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(o.Issuer, o.Audience, Principals.ClaimsOf(u), DateTime.UtcNow, expires, creds);
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public static TokenValidationParameters Validation(JwtOptions o) => new()
    {
        ValidateIssuer = true, ValidIssuer = o.Issuer,
        ValidateAudience = true, ValidAudience = o.Audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Key)),
        ValidateLifetime = true, ClockSkew = TimeSpan.FromMinutes(2),
        NameClaimType = ClaimTypes.Name
    };
}
