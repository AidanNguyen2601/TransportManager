using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Core.Application;

public sealed record SessionUser(Guid Id, string UserName, string FullName, string? Email, string? Phone, Guid? DepartmentId,
    string? DepartmentName, string? PositionName, IReadOnlyList<string> Permissions, int SecurityStamp, bool MustChangePassword,
    UserKind Kind, Guid? PartnerId, Guid? DriverId, DataScope Scope = DataScope.All);

public sealed class AuthService(IAppDbFactory dbf, IPasswordHasher hasher, IClock clock, ICurrentUser me)
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);
    public const string SessionEntity = "Session";

    /// <param name="webOnlyStaff">Web chỉ dành cho nhân viên; app cho cả nhân viên, khách hàng, tài xế.</param>
    public async Task<SessionUser> LoginAsync(string userName, string password, bool webOnlyStaff, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var name = (userName ?? "").Trim().ToLowerInvariant();
        var channel = webOnlyStaff ? "web" : "app";
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.UserName == name, ct);
        if (user is null || !user.IsActive)
        {
            await Log(db, AuditActions.LoginFailed, user?.Id, name, new { channel, reason = user is null ? "Không có tài khoản" : "Tài khoản đã khoá" }, ct);
            throw new AppException("Tên đăng nhập hoặc mật khẩu không đúng.");
        }
        if (user.LockedUntil > clock.UtcNow)
        {
            await Log(db, AuditActions.LoginFailed, user.Id, user.UserName, new { channel, reason = "Đang tạm khoá" }, ct);
            throw new AppException($"Tài khoản tạm khoá do nhập sai mật khẩu nhiều lần. Thử lại sau {user.LockedUntil.Value.AddHours(7):HH:mm}.");
        }

        if (!hasher.Verify(user.PasswordHash, password ?? ""))
        {
            user.FailedLoginCount++;
            var locked = user.FailedLoginCount >= MaxFailedLogins;
            if (locked)
            {
                user.LockedUntil = clock.UtcNow.Add(LockDuration);
                user.FailedLoginCount = 0;
            }
            Add(db, AuditActions.LoginFailed, user.Id, user.UserName, new { channel, reason = "Sai mật khẩu" });
            if (locked) Add(db, AuditActions.Locked, user.Id, user.UserName, new { channel, minutes = (int)LockDuration.TotalMinutes });
            await db.SaveChangesAsync(ct);
            throw new AppException("Tên đăng nhập hoặc mật khẩu không đúng.");
        }

        if (webOnlyStaff && user.Kind != UserKind.Staff)
        {
            await Log(db, AuditActions.LoginFailed, user.Id, user.UserName, new { channel, reason = "Tài khoản app đăng nhập web" }, ct);
            throw new AppException("Tài khoản khách hàng và tài xế vui lòng dùng app Vận chuyển (đường dẫn /app).");
        }
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.LastLoginAt = clock.UtcNow;
        Add(db, AuditActions.Login, user.Id, user.UserName, new { channel });
        await db.SaveChangesAsync(ct);
        return (await GetSessionAsync(db, user.Id, ct))!;
    }

    private void Add(IAppDb db, string action, Guid? userId, string userName, object details) =>
        db.Set<AuditEntry>().Add(ActivityLog.Entry(clock.UtcNow, action, SessionEntity, userId?.ToString(), details, userId, userName, me.IpAddress));

    private async Task Log(IAppDb db, string action, Guid? userId, string userName, object details, CancellationToken ct)
    {
        Add(db, action, userId, userName, details);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SessionUser?> GetSessionAsync(Guid userId, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        return await GetSessionAsync(db, userId, ct);
    }

    private static async Task<SessionUser?> GetSessionAsync(IAppDb db, Guid userId, CancellationToken ct)
    {
        var u = await db.Set<AppUser>().AsNoTracking()
            .Include(x => x.Department).Include(x => x.Position)
            .Include(x => x.Roles).ThenInclude(r => r.Role)
            .FirstOrDefaultAsync(x => x.Id == userId && x.IsActive, ct);
        if (u is null) return null;
        var perms = u.Kind != UserKind.Staff ? [] : Permissions.Effective(u.Roles.SelectMany(r => r.Role!.Permissions), u.GrantedPermissions, u.DeniedPermissions);
        var scope = u.DataScope ?? DataScopes.Widest(u.Roles.Select(r => r.Role!.DataScope));
        return new SessionUser(u.Id, u.UserName, u.FullName, u.Email, u.Phone, u.DepartmentId, u.Department?.Name,
            u.Position?.Name, perms, u.SecurityStamp, u.MustChangePassword, u.Kind, u.PartnerId, u.DriverId, scope);
    }

    public async Task ChangePasswordAsync(Guid userId, string current, string newPassword, CancellationToken ct = default)
    {
        PasswordPolicy.Validate(newPassword);
        await using var db = dbf.Create();
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(x => x.Id == userId, ct) ?? throw new NotFoundException("người dùng");
        if (!hasher.Verify(user.PasswordHash, current)) throw new AppException("Mật khẩu hiện tại không đúng.");
        user.PasswordHash = hasher.Hash(newPassword);
        user.MustChangePassword = false;
        user.SecurityStamp++;
        await db.SaveChangesAsync(ct);
    }
}

public static class PasswordPolicy
{
    public static void Validate(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8)
            throw new ValidationException("Mật khẩu tối thiểu 8 ký tự.");
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            throw new ValidationException("Mật khẩu phải có cả chữ và số.");
    }
}

public sealed record UserListItem(Guid Id, string UserName, string FullName, string? Email, string? Phone, string? EmployeeCode,
    Guid? DepartmentId, string? DepartmentName, string? PositionName, bool IsActive, DateTime? LastLoginAt, IReadOnlyList<string> Roles);

public sealed class UserEdit
{
    public Guid? Id { get; set; }
    public string UserName { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? EmployeeCode { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? PositionId { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Guid> RoleIds { get; set; } = [];
    /// <summary>Quyền cấp thêm riêng (ngoài vai trò).</summary>
    public List<string> GrantedPermissions { get; set; } = [];
    /// <summary>Quyền bị chặn riêng (dù vai trò có).</summary>
    public List<string> DeniedPermissions { get; set; } = [];
    /// <summary>Phạm vi dữ liệu đặt riêng; null = theo vai trò.</summary>
    public DataScope? DataScope { get; set; }
    /// <summary>Chỉ dùng khi tạo mới.</summary>
    public string? Password { get; set; }
}

public sealed record UserOption(Guid Id, string FullName, string? DepartmentName, string? PositionName)
{
    public override string ToString() => DepartmentName is null ? FullName : $"{FullName} ({DepartmentName})";
}

public sealed class UserAdminService(IAppDbFactory dbf, IPasswordHasher hasher, ICurrentUser me)
{
    public async Task<PagedResult<UserListItem>> ListAsync(string? search, Guid? departmentId, int page, int pageSize = 20, CancellationToken ct = default)
    {
        me.Require(Permissions.AdminUsers);
        await using var db = dbf.Create();
        var q = db.Set<AppUser>().AsNoTracking().Where(x => x.Kind == UserKind.Staff);
        if (departmentId is { } d) q = q.Where(x => x.DepartmentId == d);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var p = $"%{TextUtil.Normalize(search)}%";
            q = q.Where(x => EF.Functions.ILike(EF.Functions.Unaccent(x.FullName), p) || EF.Functions.ILike(x.UserName, p)
                             || (x.Email != null && EF.Functions.ILike(x.Email, p)) || (x.EmployeeCode != null && EF.Functions.ILike(x.EmployeeCode, p)));
        }
        return await q.OrderBy(x => x.FullName)
            .Select(x => new UserListItem(x.Id, x.UserName, x.FullName, x.Email, x.Phone, x.EmployeeCode, x.DepartmentId,
                x.Department!.Name, x.Position!.Name, x.IsActive, x.LastLoginAt, x.Roles.Select(r => r.Role!.Name).ToList()))
            .ToPagedAsync(page, pageSize, ct);
    }

    /// <summary>Nhân viên đang hoạt động.</summary>
    public async Task<List<UserOption>> OptionsAsync(CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        return await db.Set<AppUser>().AsNoTracking()
            .Where(x => x.IsActive && x.Kind == UserKind.Staff)
            .OrderBy(x => x.FullName)
            .Select(x => new UserOption(x.Id, x.FullName, x.Department!.Name, x.Position!.Name)).ToListAsync(ct);
    }

    public async Task<UserEdit> GetAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.AdminUsers);
        await using var db = dbf.Create();
        var u = await db.Set<AppUser>().AsNoTracking().Include(x => x.Roles).FirstOrDefaultAsync(x => x.Id == id && x.Kind == UserKind.Staff, ct)
                ?? throw new NotFoundException("người dùng");
        return new UserEdit
        {
            Id = u.Id, UserName = u.UserName, FullName = u.FullName, Email = u.Email, Phone = u.Phone, EmployeeCode = u.EmployeeCode,
            DepartmentId = u.DepartmentId, PositionId = u.PositionId, IsActive = u.IsActive, RoleIds = u.Roles.Select(r => r.RoleId).ToList(),
            GrantedPermissions = [.. u.GrantedPermissions], DeniedPermissions = [.. u.DeniedPermissions], DataScope = u.DataScope
        };
    }

    public async Task<Guid> SaveAsync(UserEdit m, CancellationToken ct = default)
    {
        me.Require(Permissions.AdminUsers);
        var g = new Guard().NotEmpty(m.UserName, nameof(m.UserName), "Tên đăng nhập").NotEmpty(m.FullName, nameof(m.FullName), "Họ tên")
            .MaxLength(m.UserName, 100, nameof(m.UserName), "Tên đăng nhập");
        g.Require(string.IsNullOrEmpty(m.UserName) || System.Text.RegularExpressions.Regex.IsMatch(m.UserName.Trim(), "^[a-zA-Z0-9._-]+$"),
            nameof(m.UserName), "Tên đăng nhập chỉ gồm chữ không dấu, số, dấu chấm, gạch.");
        g.ThrowIfInvalid();

        await using var db = dbf.Create();
        var name = m.UserName.Trim().ToLowerInvariant();
        if (await db.Set<AppUser>().AnyAsync(x => x.UserName == name && x.Id != m.Id, ct))
            throw new ValidationException("Tên đăng nhập đã tồn tại.");

        AppUser u;
        if (m.Id is null)
        {
            PasswordPolicy.Validate(m.Password);
            u = new AppUser { PasswordHash = hasher.Hash(m.Password!), MustChangePassword = true };
            db.Set<AppUser>().Add(u);
        }
        else
        {
            u = await db.Set<AppUser>().Include(x => x.Roles).FirstOrDefaultAsync(x => x.Id == m.Id && x.Kind == UserKind.Staff, ct) ?? throw new NotFoundException("người dùng");
            if (u.Id == me.UserId && !m.IsActive) throw new ValidationException("Không thể tự khoá tài khoản của mình.");
            if (u.IsActive != m.IsActive) u.SecurityStamp++;
        }

        u.UserName = name;
        u.FullName = m.FullName.Trim();
        var before = AccessSignature(u);
        u.Email = TextUtil.Trim(m.Email);
        u.Phone = TextUtil.Trim(m.Phone);
        u.EmployeeCode = TextUtil.Trim(m.EmployeeCode);
        u.DepartmentId = m.DepartmentId;
        u.PositionId = m.PositionId;
        u.IsActive = m.IsActive;
        var valid = Permissions.All.Select(p => p.Code).ToHashSet();
        u.GrantedPermissions = m.GrantedPermissions.Where(valid.Contains).Distinct().Order().ToList();
        u.DeniedPermissions = m.DeniedPermissions.Where(valid.Contains).Except(u.GrantedPermissions).Distinct().Order().ToList();
        u.DataScope = m.DataScope;

        var newRoles = m.RoleIds.Distinct().ToHashSet();
        u.Roles.RemoveAll(r => !newRoles.Contains(r.RoleId));
        foreach (var rid in newRoles.Where(r => u.Roles.All(x => x.RoleId != r)))
            u.Roles.Add(new UserRole { UserId = u.Id, RoleId = rid });

        if (u.Id == me.UserId)
        {
            var rolePerms = await db.Set<AppRole>().Where(r => newRoles.Contains(r.Id)).SelectMany(r => r.Permissions).ToListAsync(ct);
            if (!Permissions.Effective(rolePerms, u.GrantedPermissions, u.DeniedPermissions).Contains(Permissions.AdminUsers))
                throw new ValidationException("Không thể tự bỏ quyền quản lý người dùng của chính mình.");
        }
        // đổi vai trò / quyền / phạm vi / phòng ban: phiên đang mở phải đăng nhập lại để nhận quyền mới
        if (m.Id is not null && before != AccessSignature(u)) u.SecurityStamp++;

        await db.SaveChangesAsync(ct);
        return u.Id;
    }

    private static string AccessSignature(AppUser u) =>
        $"{string.Join(',', u.Roles.Select(r => r.RoleId).Order())}|{string.Join(',', u.GrantedPermissions)}|{string.Join(',', u.DeniedPermissions)}|{u.DataScope}|{u.DepartmentId}";

    public async Task ResetPasswordAsync(Guid userId, string newPassword, CancellationToken ct = default)
    {
        me.Require(Permissions.AdminUsers);
        PasswordPolicy.Validate(newPassword);
        await using var db = dbf.Create();
        var u = await db.Set<AppUser>().FirstOrDefaultAsync(x => x.Id == userId, ct) ?? throw new NotFoundException("người dùng");
        u.PasswordHash = hasher.Hash(newPassword);
        u.MustChangePassword = true;
        u.LockedUntil = null;
        u.FailedLoginCount = 0;
        u.SecurityStamp++;
        await db.SaveChangesAsync(ct);
    }
}

public sealed record AppAccount(Guid Id, string UserName, string FullName, string? Phone, string? Email, bool IsActive, DateTime? LastLoginAt);

/// <summary>Tài khoản app cho khách hàng và tài xế: tên đăng nhập là số điện thoại, mật khẩu tạm sinh ngẫu nhiên.</summary>
public sealed class AppAccountService(IAppDbFactory dbf, IPasswordHasher hasher, ICurrentUser me)
{
    private void Require(UserKind kind) => me.Require(kind == UserKind.Driver ? Permissions.FleetManage : Permissions.PartnerManage);

    public async Task<List<AppAccount>> ListAsync(UserKind kind, Guid ownerId, CancellationToken ct = default)
    {
        Require(kind);
        await using var db = dbf.Create();
        return await db.Set<AppUser>().AsNoTracking().Where(u => u.Kind == kind && (kind == UserKind.Driver ? u.DriverId == ownerId : u.PartnerId == ownerId))
            .OrderBy(u => u.FullName).Select(u => new AppAccount(u.Id, u.UserName, u.FullName, u.Phone, u.Email, u.IsActive, u.LastLoginAt)).ToListAsync(ct);
    }

    /// <summary>Cấp mới hoặc cấp lại mật khẩu. Trả về tên đăng nhập và mật khẩu tạm.</summary>
    public async Task<(string UserName, string Password)> IssueAsync(UserKind kind, Guid ownerId, string fullName, string phone, string? email, CancellationToken ct = default)
    {
        Require(kind);
        if (kind == UserKind.Staff) throw new ForbiddenException();
        var name = TextUtil.Phone(phone);
        new Guard().NotEmpty(fullName, "FullName", "Họ tên")
            .Require(name is not null && System.Text.RegularExpressions.Regex.IsMatch(name, @"^0\d{9,10}$"), "Phone", "Số điện thoại không hợp lệ (VD 0903123456).").ThrowIfInvalid();
        await using var db = dbf.Create();
        var u = await db.Set<AppUser>().FirstOrDefaultAsync(x => x.UserName == name, ct);
        if (u is not null && (u.Kind != kind || (kind == UserKind.Driver ? u.DriverId != ownerId : u.PartnerId != ownerId)))
            throw new ValidationException($"Số điện thoại {name} đã dùng cho tài khoản khác.");
        if (u is null) { u = new AppUser { UserName = name!, Kind = kind }; db.Set<AppUser>().Add(u); }
        if (kind == UserKind.Driver) u.DriverId = ownerId; else u.PartnerId = ownerId;
        var password = NewPassword();
        u.FullName = fullName.Trim(); u.Phone = name; u.Email = TextUtil.Trim(email); u.IsActive = true; u.MustChangePassword = true;
        u.PasswordHash = hasher.Hash(password); u.SecurityStamp++; u.FailedLoginCount = 0; u.LockedUntil = null;
        await db.SaveChangesAsync(ct);
        return (u.UserName, password);
    }

    public async Task SetActiveAsync(Guid userId, bool active, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var u = await db.Set<AppUser>().FirstOrDefaultAsync(x => x.Id == userId && x.Kind != UserKind.Staff, ct) ?? throw new NotFoundException("tài khoản");
        Require(u.Kind);
        u.IsActive = active; u.SecurityStamp++;
        await db.SaveChangesAsync(ct);
    }

    private static string NewPassword()
    {
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
        var core = string.Create(6, 0, (span, _) => { for (var i = 0; i < span.Length; i++) span[i] = chars[System.Security.Cryptography.RandomNumberGenerator.GetInt32(chars.Length)]; });
        return $"Vc{core}{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10, 99)}";
    }
}

public sealed record RoleItem(Guid Id, string Code, string Name, string? Description, bool IsSystem, List<string> Permissions, int UserCount, DataScope DataScope = DataScope.All);

public sealed class RoleService(IAppDbFactory dbf, ICurrentUser me)
{
    public async Task<List<RoleItem>> ListAsync(CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var counts = await db.Set<UserRole>().GroupBy(x => x.RoleId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
        var roles = await db.Set<AppRole>().AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        return roles.Select(r => new RoleItem(r.Id, r.Code, r.Name, r.Description, r.IsSystem, r.Permissions, counts.GetValueOrDefault(r.Id), r.DataScope)).ToList();
    }

    public async Task SaveAsync(RoleItem m, CancellationToken ct = default)
    {
        me.Require(Permissions.AdminRoles);
        new Guard().NotEmpty(m.Code, "Code", "Mã vai trò").NotEmpty(m.Name, "Name", "Tên vai trò").ThrowIfInvalid();
        var valid = Permissions.All.Select(p => p.Code).ToHashSet();
        await using var db = dbf.Create();
        var role = m.Id == Guid.Empty ? null : await db.Set<AppRole>().FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (role is null)
        {
            if (await db.Set<AppRole>().AnyAsync(x => x.Code == m.Code.Trim(), ct)) throw new ValidationException("Mã vai trò đã tồn tại.");
            role = new AppRole { Code = m.Code.Trim() };
            db.Set<AppRole>().Add(role);
        }
        role.Name = m.Name.Trim();
        role.Description = TextUtil.Trim(m.Description);
        var perms = m.Permissions.Where(valid.Contains).Distinct().Order().ToList();
        var changed = role.Id != Guid.Empty && (role.DataScope != m.DataScope || !role.Permissions.Order().SequenceEqual(perms));
        role.Permissions = perms;
        role.DataScope = m.DataScope;
        // quyền hoặc phạm vi đổi: người đang có vai trò này phải đăng nhập lại để nhận quyền mới (trước đây phải chờ phiên cũ hết hạn)
        if (changed)
            await db.Set<AppUser>().Where(u => u.Roles.Any(r => r.RoleId == role.Id)).ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, u => u.SecurityStamp + 1), ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.AdminRoles);
        await using var db = dbf.Create();
        var role = await db.Set<AppRole>().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("vai trò");
        if (role.IsSystem) throw new AppException("Không xoá được vai trò hệ thống.");
        db.Set<AppRole>().Remove(role);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class DirectoryService(IAppDbFactory dbf) : IDirectory
{
    public async Task<IReadOnlyList<Guid>> StaffWithPermissionAsync(string permission, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        return await db.Set<AppUser>().Where(u => u.IsActive && u.Kind == UserKind.Staff && !u.DeniedPermissions.Contains(permission)
                && (u.GrantedPermissions.Contains(permission) || u.Roles.Any(r => r.Role!.Permissions.Contains(permission))))
            .Select(u => u.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> CustomerUsersAsync(Guid partnerId, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        return await db.Set<AppUser>().Where(u => u.IsActive && u.Kind == UserKind.Customer && u.PartnerId == partnerId).Select(u => u.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> DriverUsersAsync(Guid driverId, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        return await db.Set<AppUser>().Where(u => u.IsActive && u.Kind == UserKind.Driver && u.DriverId == driverId).Select(u => u.Id).ToListAsync(ct);
    }

    public async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid> userIds, CancellationToken ct = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        await using var db = dbf.Create();
        return await db.Set<AppUser>().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }
}
