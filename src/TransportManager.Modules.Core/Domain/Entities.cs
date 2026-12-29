using TransportManager.SharedKernel;

namespace TransportManager.Modules.Core.Domain;

// ======================= NGƯỜI DÙNG & PHÂN QUYỀN (schema core) =======================

public enum UserKind { Staff = 0, Customer = 1, Driver = 2 }

public class AppUser : Entity
{
    public UserKind Kind { get; set; }
    /// <summary>Công ty khách hàng (loại Customer).</summary>
    public Guid? PartnerId { get; set; }
    /// <summary>Hồ sơ tài xế (loại Driver).</summary>
    public Guid? DriverId { get; set; }
    public string UserName { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string PasswordHash { get; set; } = "";
    public string? EmployeeCode { get; set; }
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public Guid? PositionId { get; set; }
    public Position? Position { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public DateTime? LastLoginAt { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public int FailedLoginCount { get; set; }
    public DateTime? LockedUntil { get; set; }
    /// <summary>Tăng khi đổi mật khẩu / khoá tài khoản để vô hiệu phiên đăng nhập cũ.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int SecurityStamp { get; set; }
    /// <summary>Quyền cấp thêm riêng cho người này (ngoài vai trò).</summary>
    public List<string> GrantedPermissions { get; set; } = [];
    /// <summary>Quyền bị chặn riêng (dù vai trò có).</summary>
    public List<string> DeniedPermissions { get; set; } = [];
    /// <summary>Phạm vi dữ liệu đặt riêng; null = theo vai trò.</summary>
    public DataScope? DataScope { get; set; }
    public List<UserRole> Roles { get; set; } = [];
}

public class AppRole : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public List<string> Permissions { get; set; } = [];
    /// <summary>Phạm vi dữ liệu kinh doanh của vai trò.</summary>
    public DataScope DataScope { get; set; }
}

public class UserRole
{
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }
    public AppRole? Role { get; set; }
}

[NotAudited]
public class Notification : Entity
{
    public Guid UserId { get; set; }
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string? Link { get; set; }
    public string? Module { get; set; }
    public string? DedupKey { get; set; }
    public DateTime? ReadAt { get; set; }
}

/// <summary>File đính kèm dùng chung cho mọi phân hệ (văn bản, hợp đồng, cuộc họp, bài viết...).</summary>
public class Attachment : Entity
{
    public string OwnerType { get; set; } = "";
    public Guid OwnerId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public string StorageKey { get; set; } = "";
    /// <summary>Phân loại trong đối tượng, ví dụ: "main" (bản chính), "draft", "minutes", "cover".</summary>
    public string? Category { get; set; }
}

[NotAudited]
public class AuditEntry
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string Action { get; set; } = "";      // AuditActions: Added / Modified / Deleted / Login / Download...
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string? Changes { get; set; }          // JSON
    public string? IpAddress { get; set; }
}

/// <summary>Cấu hình riêng của người dùng (giao diện, cột của lưới...). Value là JSON.</summary>
[NotAudited]
public class UserPreference
{
    public Guid UserId { get; set; }
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

// ======================= DANH MỤC (schema catalog) =======================

public class Department : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public Guid? ParentId { get; set; }
    public Department? Parent { get; set; }
    public Guid? HeadUserId { get; set; }
    public string? Phone { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Position : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int Level { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Danh mục dùng chung (mã + tên).</summary>
public enum CatalogCategory
{
    ChargeCode = 1,       // Loại phí: cước vận chuyển, bốc xếp, THC, D/O, phí hải quan...
    ExpenseType = 2,      // Chi phí tài xế: cầu đường, bến bãi, ăn ở...
    DocumentType = 3,     // Chứng từ: invoice, packing list, B/L, C/O...
    CargoType = 4,        // Loại hàng
    PackageType = 5,      // Loại kiện: thùng, pallet, bao...
}

public class CatalogItem : Entity
{
    public CatalogCategory Category { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Vai trò nhà cung cấp dịch vụ vận chuyển của đối tác.</summary>
public enum CarrierKind { None = 0, Trucking = 1, ShippingLine = 2, Airline = 3, Express = 4, Agent = 5, CustomsBroker = 6, Other = 9 }

/// <summary>Khách hàng và / hoặc nhà cung cấp.</summary>
public class Partner : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsCustomer { get; set; }
    public CarrierKind Carrier { get; set; }
    public string? TaxCode { get; set; }
    public string CountryCode { get; set; } = "VN";
    public string? Address { get; set; }
    public string? ContactName { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? BankAccount { get; set; }
    /// <summary>Hạn mức công nợ (VND); 0 = không giới hạn.</summary>
    public decimal CreditLimit { get; set; }
    /// <summary>Số ngày được nợ kể từ ngày lập bảng kê.</summary>
    public int PaymentTermDays { get; set; } = 15;
    public Guid? SalesUserId { get; set; }
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum LocationKind { Address = 0, Warehouse = 1, SeaPort = 2, Airport = 3, BorderGate = 4 }

/// <summary>Địa điểm lấy / giao / trung chuyển. Zone = mã vùng dùng tra bảng giá (HCM, HAN, SHA, LAX...).</summary>
public class Location : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public LocationKind Kind { get; set; }
    public string CountryCode { get; set; } = "VN";
    public string Zone { get; set; } = "";
    public string? Address { get; set; }
    public string? ContactName { get; set; }
    public string? Phone { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Tỷ giá nhập tay: 1 ngoại tệ = Rate VND, áp dụng từ ngày Date.</summary>
public class ExchangeRate : Entity
{
    public string Currency { get; set; } = "USD";
    public DateOnly Date { get; set; }
    public decimal Rate { get; set; }
}

/// <summary>Bộ đếm sinh số chứng từ (tăng nguyên tử ở database).</summary>
[NotAudited]
public class NumberSequence
{
    public string Key { get; set; } = "";
    public int Value { get; set; }
}

public class SystemSetting
{
    public string Key { get; set; } = "";
    public string? Value { get; set; }
}

/// <summary>Báo cáo động: câu lệnh SELECT trên các bộ dữ liệu trong schema report, người có quyền thiết kế báo cáo tạo.</summary>
public class CustomReport : Entity
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "Báo cáo động";
    public string? Description { get; set; }
    public string Sql { get; set; } = "";
    /// <summary>Tham số (@ten) dạng JSON: [{name, label, type: date|text|number}].</summary>
    public string ParamsJson { get; set; } = "[]";
    /// <summary>Vai trò được xem; rỗng: mọi người có quyền xem báo cáo.</summary>
    public List<Guid> ViewRoleIds { get; set; } = [];
    public bool IsActive { get; set; } = true;
}
