using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TransportManager.Modules.Core.Application;

// ============================== THÔNG BÁO ==============================

public sealed record NotificationItem(Guid Id, string Title, string Message, string? Link, string? Module, DateTime CreatedAt, bool IsRead);

public sealed class NotificationService(IAppDbFactory dbf, IEmailSender email, ILogger<NotificationService> log) : INotificationService
{
    public async Task NotifyAsync(IEnumerable<Guid> userIds, string title, string message, string? link = null,
        string? module = null, string? dedupKey = null, bool sendEmail = false, CancellationToken ct = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return;
        await using var db = dbf.Create();
        if (dedupKey is not null)
        {
            var already = await db.Set<Notification>().Where(n => n.DedupKey == dedupKey && ids.Contains(n.UserId)).Select(n => n.UserId).ToListAsync(ct);
            ids = ids.Except(already).ToList();
            if (ids.Count == 0) return;
        }
        foreach (var id in ids)
            db.Set<Notification>().Add(new Notification { UserId = id, Title = Cut(title, 300), Message = message, Link = link, Module = module, DedupKey = dedupKey });
        await db.SaveChangesAsync(ct);

        if (sendEmail && email.IsConfigured)
        {
            var emails = await db.Set<AppUser>().Where(u => ids.Contains(u.Id) && u.Email != null && u.IsActive).Select(u => u.Email!).ToListAsync(ct);
            foreach (var to in emails)
            {
                try { await email.SendAsync(to, title, $"<p>{System.Net.WebUtility.HtmlEncode(message)}</p>", ct); }
                catch (Exception ex) { log.LogWarning(ex, "Gửi email thông báo tới {To} lỗi", to); }
            }
        }
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];
}

public sealed class MyNotifications(IAppDbFactory dbf, ICurrentUser me)
{
    public async Task<int> UnreadCountAsync(CancellationToken ct = default)
    {
        var uid = me.RequireUserId();
        await using var db = dbf.Create();
        return await db.Set<Notification>().CountAsync(n => n.UserId == uid && n.ReadAt == null, ct);
    }

    public async Task<PagedResult<NotificationItem>> ListAsync(bool unreadOnly, int page, int pageSize = 20, CancellationToken ct = default)
    {
        var uid = me.RequireUserId();
        await using var db = dbf.Create();
        return await db.Set<Notification>().AsNoTracking().Where(n => n.UserId == uid && (!unreadOnly || n.ReadAt == null))
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => new NotificationItem(n.Id, n.Title, n.Message, n.Link, n.Module, n.CreatedAt, n.ReadAt != null))
            .ToPagedAsync(page, pageSize, ct);
    }

    public async Task MarkReadAsync(Guid? id, CancellationToken ct = default)
    {
        var uid = me.RequireUserId();
        await using var db = dbf.Create();
        var now = DateTime.UtcNow;
        await db.Set<Notification>().Where(n => n.UserId == uid && n.ReadAt == null && (id == null || n.Id == id))
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
    }
}

// ============================== FILE ĐÍNH KÈM ==============================

public sealed record AttachmentItem(Guid Id, string FileName, string ContentType, long Size, string? Category, DateTime CreatedAt, string? UploadedBy);

/// <summary>Phân hệ sở hữu đối tượng quyết định ai được xem / thêm file đính kèm.</summary>
public interface IAttachmentAccessPolicy
{
    string OwnerType { get; }
    Task<bool> CanViewAsync(Guid ownerId, ICurrentUser user, CancellationToken ct);
    Task<bool> CanEditAsync(Guid ownerId, ICurrentUser user, CancellationToken ct);
}

public sealed class AttachmentService(IAppDbFactory dbf, IFileStorage storage, ICurrentUser me, IEnumerable<IAttachmentAccessPolicy> policies)
{
    /// <summary>File nội bộ: khách hàng không thấy.</summary>
    public const string InternalCategory = "internal";
    public const long MaxFileSize = 50L * 1024 * 1024;

    private static readonly HashSet<string> BlockedExtensions = [".exe", ".bat", ".cmd", ".com", ".msi", ".ps1", ".sh", ".js", ".vbs", ".dll", ".scr"];

    private IAttachmentAccessPolicy? Policy(string ownerType) => policies.FirstOrDefault(p => p.OwnerType == ownerType);

    public async Task<bool> CanViewAsync(string ownerType, Guid ownerId, CancellationToken ct = default) =>
        me.IsAuthenticated && (Policy(ownerType) is { } p ? await p.CanViewAsync(ownerId, me, ct) : me.IsStaff());

    public async Task<bool> CanEditAsync(string ownerType, Guid ownerId, CancellationToken ct = default) =>
        me.IsAuthenticated && (Policy(ownerType) is { } p ? await p.CanEditAsync(ownerId, me, ct) : me.IsStaff());

    public async Task<List<AttachmentItem>> ListAsync(string ownerType, Guid ownerId, CancellationToken ct = default)
    {
        if (!await CanViewAsync(ownerType, ownerId, ct)) throw new ForbiddenException();
        await using var db = dbf.Create();
        var items = await db.Set<Attachment>().AsNoTracking().Where(a => a.OwnerType == ownerType && a.OwnerId == ownerId && (!me.IsCustomer || a.Category != InternalCategory))
            .OrderBy(a => a.CreatedAt).ToListAsync(ct);
        var names = await db.Set<AppUser>().Where(u => items.Select(i => i.CreatedBy).Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return items.Select(a => new AttachmentItem(a.Id, a.FileName, a.ContentType, a.Size, a.Category, a.CreatedAt,
            a.CreatedBy is { } c ? names.GetValueOrDefault(c) : null)).ToList();
    }

    public static void ValidateFile(string fileName, long size)
    {
        if (size <= 0) throw new ValidationException("File rỗng.");
        if (size > MaxFileSize) throw new ValidationException($"File tối đa {MaxFileSize / 1024 / 1024} MB.");
        if (BlockedExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant())) throw new ValidationException("Loại file này không được phép tải lên.");
    }

    public async Task<Guid> UploadAsync(string ownerType, Guid ownerId, Stream content, string fileName, string? contentType, long size,
        string? category = null, CancellationToken ct = default)
    {
        if (!await CanEditAsync(ownerType, ownerId, ct)) throw new ForbiddenException();
        ValidateFile(fileName, size);
        var safeName = Path.GetFileName(fileName);
        var key = await storage.SaveAsync(content, $"{ownerType}/{ownerId:N}", safeName, ct);
        await using var db = dbf.Create();
        var a = new Attachment
        {
            OwnerType = ownerType, OwnerId = ownerId, FileName = safeName, ContentType = contentType ?? "application/octet-stream",
            Size = size, StorageKey = key, Category = category
        };
        db.Set<Attachment>().Add(a);
        await db.SaveChangesAsync(ct);
        return a.Id;
    }

    public async Task<(Attachment Meta, Stream Content)> OpenAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var a = await db.Set<Attachment>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("file");
        if (!await CanViewAsync(a.OwnerType, a.OwnerId, ct) || (me.IsCustomer && a.Category == InternalCategory)) throw new ForbiddenException();
        var s = await storage.OpenReadAsync(a.StorageKey, ct) ?? throw new NotFoundException("nội dung file");
        return (a, s);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var a = await db.Set<Attachment>().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("file");
        if (!await CanEditAsync(a.OwnerType, a.OwnerId, ct) || (!me.IsStaff() && a.CreatedBy != me.UserId)) throw new ForbiddenException();
        db.Set<Attachment>().Remove(a);
        await db.SaveChangesAsync(ct);
        await storage.DeleteAsync(a.StorageKey, ct);
    }
}

// ============================== NHẬT KÝ ==============================

public sealed class AuditQueryService(IAppDbFactory dbf, ICurrentUser me)
{
    /// <param name="search">Người thực hiện (gần đúng), Id đối tượng hoặc địa chỉ IP (chính xác).</param>
    public async Task<PagedResult<AuditEntry>> ListAsync(string? entityType, string? action, string? search, DateOnly? from, DateOnly? to, int page, int pageSize = 50, CancellationToken ct = default)
    {
        me.Require(Permissions.AdminAudit);
        await using var db = dbf.Create();
        var q = db.Set<AuditEntry>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(entityType)) q = q.Where(x => x.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(x => x.Action == action);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(x => EF.Functions.ILike(x.UserName!, $"%{s}%") || x.EntityId == s || x.IpAddress == s);
        }
        if (from is { } f) { var fu = f.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(-7); q = q.Where(x => x.At >= fu); }
        if (to is { } t) { var tu = t.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(-7); q = q.Where(x => x.At < tu); }
        return await q.OrderByDescending(x => x.Id).ToPagedAsync(page, pageSize, ct);
    }

    public async Task<List<string>> EntityTypesAsync(CancellationToken ct = default)
    {
        me.Require(Permissions.AdminAudit);
        await using var db = dbf.Create();
        return await db.Set<AuditEntry>().Select(x => x.EntityType).Distinct().OrderBy(x => x).ToListAsync(ct);
    }
}

