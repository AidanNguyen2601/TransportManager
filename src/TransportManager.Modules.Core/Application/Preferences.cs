using System.Text.Json;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Core.Application;

// ============================== CẤU HÌNH NGƯỜI DÙNG ==============================

/// <summary>
/// Cấu hình riêng từng người (giao diện, cột của lưới...) lưu dạng JSON theo khoá.
/// Mặc định của công ty lưu ở core.settings với khoá "pref:{key}", quản trị đặt.
/// </summary>
public sealed class PreferenceService(IAppDbFactory dbf, ICurrentUser me, IClock clock)
{
    public const int MaxKeyLength = 100;
    public const int MaxValueLength = 64 * 1024;
    private static string CompanyKey(string key) => "pref:" + key;

    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        var uid = me.RequireUserId();
        await using var db = dbf.Create();
        return await db.Set<UserPreference>().AsNoTracking().Where(x => x.UserId == uid && x.Key == key).Select(x => x.Value).FirstOrDefaultAsync(ct);
    }

    /// <summary>Lưu cấu hình của người dùng hiện tại; value null thì xoá (về mặc định).</summary>
    public async Task SetAsync(string key, string? value, CancellationToken ct = default)
    {
        var uid = me.RequireUserId();
        Check(key, value);
        await using var db = dbf.Create();
        var row = await db.Set<UserPreference>().FirstOrDefaultAsync(x => x.UserId == uid && x.Key == key, ct);
        if (value is null)
        {
            if (row is null) return;
            db.Set<UserPreference>().Remove(row);
        }
        else if (row is null) db.Set<UserPreference>().Add(new UserPreference { UserId = uid, Key = key, Value = value, UpdatedAt = clock.UtcNow });
        else { row.Value = value; row.UpdatedAt = clock.UtcNow; }
        await db.SaveChangesAsync(ct);
    }

    public async Task<string?> GetCompanyAsync(string key, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var k = CompanyKey(key);
        return await db.Set<SystemSetting>().AsNoTracking().Where(x => x.Key == k).Select(x => x.Value).FirstOrDefaultAsync(ct);
    }

    /// <summary>Đặt mặc định cho mọi người (ai chưa tự cấu hình thì dùng). Cần quyền Thiết lập.</summary>
    public async Task SetCompanyAsync(string key, string? value, CancellationToken ct = default)
    {
        me.Require(Permissions.Setup);
        Check(key, value);
        await using var db = dbf.Create();
        var k = CompanyKey(key);
        var row = await db.Set<SystemSetting>().FirstOrDefaultAsync(x => x.Key == k, ct);
        if (value is null) { if (row is not null) db.Set<SystemSetting>().Remove(row); }
        else if (row is null) db.Set<SystemSetting>().Add(new SystemSetting { Key = k, Value = value });
        else row.Value = value;
        await db.SaveChangesAsync(ct);
    }

    private static void Check(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > MaxKeyLength) throw new ValidationException("Khoá cấu hình không hợp lệ.");
        if (value is null) return;
        if (value.Length > MaxValueLength) throw new ValidationException("Cấu hình quá lớn.");
        try { using var _ = JsonDocument.Parse(value); }
        catch (JsonException) { throw new ValidationException("Cấu hình phải là JSON hợp lệ."); }
    }
}

// ============================== NHẬT KÝ THAO TÁC ==============================

/// <summary>Ghi nhật ký thao tác của người dùng hiện tại (không phải thay đổi dữ liệu).</summary>
public sealed class ActivityLog(IAppDbFactory dbf, ICurrentUser me, IClock clock) : IActivityLog
{
    public async Task LogAsync(string action, string entityType, string? entityId = null, object? details = null, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        db.Set<AuditEntry>().Add(Entry(clock.UtcNow, action, entityType, entityId, details, me.UserId, me.UserName, me.IpAddress));
        await db.SaveChangesAsync(ct);
    }

    internal static AuditEntry Entry(DateTime at, string action, string entityType, string? entityId, object? details, Guid? userId, string? userName, string? ip) => new()
    {
        At = at, Action = action, EntityType = entityType, EntityId = entityId ?? "",
        Changes = details is null ? null : JsonSerializer.Serialize(details),
        UserId = userId, UserName = userName is { Length: > 100 } ? userName[..100] : userName, IpAddress = ip is { Length: > 64 } ? ip[..64] : ip
    };
}

// ============================== PHẠM VI DỮ LIỆU ==============================

/// <summary>
/// Người phụ trách mà người dùng hiện tại được xem dữ liệu kinh doanh.
/// Toàn công ty: null (không lọc). Phòng ban: nhân viên thuộc phòng ban của mình và phòng ban con. Chỉ của tôi: chính mình.
/// Khách hàng, tài xế dùng app đã có bộ lọc riêng (công ty / hồ sơ tài xế) nên trả null.
/// </summary>
public sealed class DataScopeService(IAppDbFactory dbf, ICurrentUser me) : IDataScope
{
    public async Task<IReadOnlyCollection<Guid>?> OwnersAsync(CancellationToken ct = default)
    {
        if (!me.IsAuthenticated || me.IsCustomer || me.IsDriver || me.Scope == DataScope.All) return null;
        var uid = me.RequireUserId();
        if (me.Scope == DataScope.Own || me.DepartmentId is not { } dept) return [uid];

        await using var db = dbf.Create();
        var all = await db.Set<Department>().AsNoTracking().Select(d => new { d.Id, d.ParentId }).ToListAsync(ct);
        var depts = new HashSet<Guid> { dept };
        for (var added = true; added;)
        {
            added = false;
            foreach (var d in all) if (d.ParentId is { } p && depts.Contains(p) && depts.Add(d.Id)) added = true;
        }
        var users = await db.Set<AppUser>().AsNoTracking().Where(u => u.Kind == UserKind.Staff && u.DepartmentId != null && depts.Contains(u.DepartmentId.Value)).Select(u => u.Id).ToListAsync(ct);
        return [.. users.Append(uid).Distinct()];
    }
}
