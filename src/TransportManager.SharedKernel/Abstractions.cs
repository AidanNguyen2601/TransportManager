using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace TransportManager.SharedKernel;

/// <summary>Entity gốc: khoá Guid v7 (tăng dần theo thời gian, tốt cho index PostgreSQL) + thông tin audit.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
}

/// <summary>Entity không ghi nhật ký thay đổi (bảng ghi nhiều: lượt xem, thông báo...).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NotAuditedAttribute : Attribute;

/// <summary>Người dùng của request / phiên Blazor hiện tại. Job nền: IsAuthenticated = false.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    string? UserName { get; }
    string? FullName { get; }
    Guid? DepartmentId { get; }
    bool IsAuthenticated { get; }
    IReadOnlySet<string> Permissions { get; }
    bool HasPermission(string permission);
    /// <summary>Khách hàng dùng app: chỉ thấy đơn của công ty mình.</summary>
    bool IsCustomer { get; }
    /// <summary>Tài xế dùng app: chỉ thấy chuyến của mình.</summary>
    bool IsDriver { get; }
    /// <summary>Công ty khách hàng của tài khoản (loại Khách hàng).</summary>
    Guid? PartnerId { get; }
    /// <summary>Hồ sơ tài xế của tài khoản (loại Tài xế).</summary>
    Guid? DriverId { get; }
    /// <summary>Địa chỉ IP của người dùng (ghi nhật ký). Job nền: null.</summary>
    string? IpAddress => null;
    /// <summary>Phạm vi dữ liệu kinh doanh (rộng nhất trong các vai trò, hoặc phạm vi đặt riêng cho người dùng).</summary>
    DataScope Scope => DataScope.All;
}

public static class CurrentUserExtensions
{
    public static Guid RequireUserId(this ICurrentUser user) =>
        user.UserId ?? throw new ForbiddenException("Bạn cần đăng nhập.");

    public static void Require(this ICurrentUser user, string permission)
    {
        if (!user.HasPermission(permission)) throw new ForbiddenException();
    }

    public static bool IsStaff(this ICurrentUser u) => u.IsAuthenticated && !u.IsCustomer && !u.IsDriver;

    /// <summary>Có ít nhất một trong các quyền.</summary>
    public static void RequireAny(this ICurrentUser user, params string[] permissions)
    {
        if (!permissions.Any(user.HasPermission)) throw new ForbiddenException();
    }

    public static Guid RequirePartner(this ICurrentUser u) => u is { IsCustomer: true, PartnerId: { } p } ? p : throw new ForbiddenException("Chức năng dành cho tài khoản khách hàng.");
    public static Guid RequireDriver(this ICurrentUser u) => u is { IsDriver: true, DriverId: { } d } ? d : throw new ForbiddenException("Chức năng dành cho tài khoản tài xế.");
}

/// <summary>Ghi nhật ký thao tác không làm thay đổi dữ liệu (đăng xuất, tải file, xuất file...).</summary>
public interface IActivityLog
{
    Task LogAsync(string action, string entityType, string? entityId = null, object? details = null, CancellationToken ct = default);
}

/// <summary>Mã thao tác trong nhật ký. Added / Modified / Deleted do DbContext tự ghi.</summary>
public static class AuditActions
{
    public const string Added = "Added";
    public const string Modified = "Modified";
    public const string Deleted = "Deleted";
    public const string Login = "Login";
    public const string LoginFailed = "LoginFailed";
    public const string Locked = "Locked";
    public const string Logout = "Logout";
    public const string Download = "Download";
    public const string View = "View";
    public const string Export = "Export";

    public static readonly IReadOnlyList<(string Code, string Name)> All =
    [
        (Added, "Thêm"), (Modified, "Sửa"), (Deleted, "Xoá"),
        (Login, "Đăng nhập"), (LoginFailed, "Đăng nhập sai"), (Locked, "Khoá tài khoản"), (Logout, "Đăng xuất"),
        (View, "Xem file"), (Download, "Tải file"), (Export, "Xuất dữ liệu"),
    ];

    public static string Name(string code) => All.FirstOrDefault(x => x.Code == code).Name ?? code;
}

public interface IClock
{
    DateTime UtcNow { get; }
    /// <summary>Ngày hiện tại theo giờ Việt Nam (UTC+7).</summary>
    DateOnly Today { get; }
}

/// <summary>DbContext dùng chung cho các phân hệ (một database, mỗi phân hệ một schema).</summary>
public interface IAppDb : IAsyncDisposable, IDisposable
{
    DbSet<T> Set<T>() where T : class;
    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Tạo DbContext cho từng thao tác — an toàn cho Blazor Server (nhiều thao tác song song trong một phiên).</summary>
public interface IAppDbFactory
{
    IAppDb Create();
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public interface IEmailSender
{
    bool IsConfigured { get; }
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default);
}

/// <summary>Lưu file. Bản hiện tại lưu đĩa cục bộ (volume Docker); có thể thay bằng MinIO/S3.</summary>
public interface IFileStorage
{
    Task<string> SaveAsync(Stream content, string folder, string fileName, CancellationToken ct = default);
    Task<Stream?> OpenReadAsync(string key, CancellationToken ct = default);
    Task DeleteAsync(string key, CancellationToken ct = default);
}

/// <summary>Thông báo trong ứng dụng (chuông, app mobile) và email (nếu cấu hình SMTP).</summary>
public interface INotificationService
{
    /// <param name="dedupKey">Nếu có: không gửi lại thông báo trùng khoá cho cùng người nhận (dùng cho job nhắc việc).</param>
    Task NotifyAsync(IEnumerable<Guid> userIds, string title, string message, string? link = null,
        string? module = null, string? dedupKey = null, bool sendEmail = false, CancellationToken ct = default);
}

/// <summary>Tra cứu người dùng cho các phân hệ nghiệp vụ.</summary>
public interface IDirectory
{
    Task<IReadOnlyList<Guid>> StaffWithPermissionAsync(string permission, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> CustomerUsersAsync(Guid partnerId, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> DriverUsersAsync(Guid driverId, CancellationToken ct = default);
    Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid> userIds, CancellationToken ct = default);
}

/// <summary>Đếm việc cần làm, hiển thị trên trang chủ và app.</summary>
public interface IDashboardContributor
{
    Task<IEnumerable<DashboardItem>> GetAsync(CancellationToken ct);
}

/// <summary>Công nợ phải thu hiện tại của khách (phân hệ Tài chính cung cấp) — dùng kiểm tra hạn mức khi xác nhận đơn.</summary>
public interface IReceivableQuery
{
    Task<decimal> OutstandingAsync(Guid partnerId, CancellationToken ct = default);
}

public sealed record DashboardItem(string Module, string Label, int Count, string Link, string Severity = "info");

/// <summary>Job nền chạy định kỳ (nhắc hạn xử lý văn bản, hợp đồng sắp hết hạn, nhắc họp...).</summary>
public interface IScheduledJob
{
    string Name { get; }
    TimeSpan Interval { get; }
    Task RunAsync(CancellationToken ct);
}
