namespace TransportManager.SharedKernel;

/// <summary>
/// Mã quyền cho nhân viên. Vai trò = tập mã quyền (Quản trị › Vai trò); từng người có thể được cấp thêm hoặc chặn riêng quyền.
/// Quyền "xem" và "quản lý" theo phân hệ, thêm quyền riêng cho thao tác nhạy cảm (huỷ, duyệt, xác nhận tiền, xuất dữ liệu).
/// </summary>
public static class Permissions
{
    public const string AdminUsers = "admin.users";
    public const string AdminRoles = "admin.roles";
    public const string AdminAudit = "admin.audit";
    public const string Setup = "admin.setup";                  // công ty, danh mục, địa điểm, tỷ giá

    public const string PartnerManage = "partner.manage";       // khách hàng, đối tác, tài khoản app khách
    public const string SalesView = "sales.view";
    public const string SalesManage = "sales.manage";           // bảng giá, báo giá
    public const string OrderView = "order.view";
    public const string OrderManage = "order.manage";
    public const string OrderCancel = "order.cancel";

    public const string DispatchView = "dispatch.view";
    public const string DispatchManage = "dispatch.manage";     // ghép chuyến, giao xe, tài xế
    public const string DispatchApprove = "dispatch.approve";   // duyệt chi phí tài xế
    public const string FleetManage = "fleet.manage";           // xe, tài xế, bảo dưỡng, nhiên liệu

    public const string ForwardingView = "forwarding.view";
    public const string ForwardingManage = "forwarding.manage"; // lô quốc tế, container, chứng từ, hải quan

    public const string FinanceView = "finance.view";
    public const string FinanceManage = "finance.manage";       // doanh thu, chi phí, bảng kê, ghi thu chi
    public const string FinanceApprove = "finance.approve";     // xác nhận / từ chối khoản khách báo đã chuyển
    public const string ReportView = "report.view";
    public const string ReportExport = "report.export";         // xuất Excel báo cáo, danh sách
    public const string ReportDesign = "report.design";         // tạo báo cáo động bằng câu lệnh SQL

    public sealed record PermissionInfo(string Code, string Name, string Group);

    public static readonly IReadOnlyList<PermissionInfo> All =
    [
        new(AdminUsers, "Quản lý người dùng", "Quản trị"),
        new(AdminRoles, "Quản lý vai trò & phân quyền", "Quản trị"),
        new(AdminAudit, "Xem nhật ký thao tác", "Quản trị"),
        new(Setup, "Thông tin công ty, danh mục, địa điểm, tỷ giá", "Quản trị"),
        new(PartnerManage, "Quản lý khách hàng & đối tác", "Kinh doanh"),
        new(SalesView, "Xem bảng giá, báo giá", "Kinh doanh"),
        new(SalesManage, "Lập bảng giá, báo giá", "Kinh doanh"),
        new(OrderView, "Xem đơn hàng", "Đơn hàng"),
        new(OrderManage, "Tạo, xác nhận, cập nhật đơn hàng", "Đơn hàng"),
        new(OrderCancel, "Huỷ đơn hàng", "Đơn hàng"),
        new(DispatchView, "Xem chuyến xe", "Điều phối"),
        new(DispatchManage, "Ghép chuyến, giao xe, huỷ chuyến", "Điều phối"),
        new(DispatchApprove, "Duyệt chi phí tài xế", "Điều phối"),
        new(FleetManage, "Quản lý xe, tài xế, bảo dưỡng, nhiên liệu", "Đội xe"),
        new(ForwardingView, "Xem lô hàng quốc tế", "Quốc tế"),
        new(ForwardingManage, "Lập lô, container, chứng từ, hải quan", "Quốc tế"),
        new(FinanceView, "Xem doanh thu, chi phí, công nợ", "Tài chính"),
        new(FinanceManage, "Ghi phí, lập bảng kê, ghi thu chi", "Tài chính"),
        new(FinanceApprove, "Xác nhận khoản khách báo đã chuyển", "Tài chính"),
        new(ReportView, "Xem báo cáo", "Báo cáo"),
        new(ReportExport, "Xuất Excel báo cáo và danh sách", "Báo cáo"),
        new(ReportDesign, "Tạo báo cáo động bằng câu lệnh SQL", "Báo cáo"),
    ];

    /// <summary>Quyền mới tách từ quyền cũ: vai trò đang có quyền cũ được cấp quyền mới (giữ nguyên khả năng như trước).</summary>
    public static readonly IReadOnlyList<(string From, string To)> SplitFrom =
    [
        (OrderManage, OrderCancel), (DispatchManage, DispatchApprove), (FinanceManage, FinanceApprove), (ReportView, ReportExport), (AdminRoles, ReportDesign),
    ];

    /// <summary>Quyền thực tế = quyền của các vai trò + quyền cấp thêm − quyền bị chặn.</summary>
    public static List<string> Effective(IEnumerable<string> fromRoles, IEnumerable<string>? granted, IEnumerable<string>? denied)
    {
        var valid = All.Select(p => p.Code).ToHashSet();
        var set = fromRoles.Concat(granted ?? []).Where(valid.Contains).ToHashSet();
        set.ExceptWith(denied ?? []);
        return [.. set.Order()];
    }
}

/// <summary>
/// Phạm vi dữ liệu kinh doanh (khách hàng, báo giá, đơn hàng, công nợ phải thu) theo người phụ trách khách hàng / đơn.
/// Điều phối, đội xe, chứng từ quốc tế là nghiệp vụ vận hành chung: không giới hạn theo phạm vi.
/// </summary>
public enum DataScope
{
    /// <summary>Toàn công ty.</summary>
    All = 0,
    /// <summary>Phòng ban của mình và các phòng ban con.</summary>
    Department = 1,
    /// <summary>Chỉ khách hàng, đơn mình phụ trách.</summary>
    Own = 2,
}

public static class DataScopes
{
    public static string Name(DataScope s) => s switch { DataScope.All => "Toàn công ty", DataScope.Department => "Phòng ban (gồm phòng ban con)", _ => "Chỉ của tôi" };
    /// <summary>Nhiều vai trò: lấy phạm vi rộng nhất.</summary>
    public static DataScope Widest(IEnumerable<DataScope> scopes) => scopes.DefaultIfEmpty(DataScope.Own).Min();
}

/// <summary>Danh sách người phụ trách mà người dùng hiện tại được xem dữ liệu. null = toàn công ty.</summary>
public interface IDataScope
{
    Task<IReadOnlyCollection<Guid>?> OwnersAsync(CancellationToken ct = default);
}

/// <summary>Loại đối tượng cho file đính kèm.</summary>
public static class EntityTypes
{
    public const string Order = "order";
    public const string TripStop = "tripstop";
    public const string Expense = "expense";
    public const string ShipmentDoc = "shipdoc";
    public const string Shipment = "shipment";
    public const string Vehicle = "vehicle";
    public const string Driver = "driver";
}

/// <summary>Giờ Việt Nam (UTC+7) — dữ liệu lưu UTC.</summary>
public static class VnTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);
    public static DateTime ToUtc(DateOnly d, TimeOnly t) => DateTime.SpecifyKind(d.ToDateTime(t) - Offset, DateTimeKind.Utc);
    public static DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local - Offset, DateTimeKind.Utc);
    public static DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc + Offset, DateTimeKind.Unspecified);
    public static DateOnly DateOf(DateTime utc) => DateOnly.FromDateTime(utc + Offset);
}

/// <summary>Tháng dạng yyyyMM.</summary>
public static class Period
{
    public static int Of(DateOnly d) => d.Year * 100 + d.Month;
    public static int Of(int year, int month) => year * 100 + month;
    public static DateOnly Start(int period) => new(period / 100, period % 100, 1);
    public static DateOnly End(int period) => Start(period).AddMonths(1).AddDays(-1);
    public static int Previous(int period) => Of(Start(period).AddMonths(-1));
    public static string Text(int period) => $"{period % 100:00}/{period / 100}";
}

public static class TextUtil
{
    /// <summary>Bỏ dấu tiếng Việt, chữ thường — dùng cho tìm kiếm phía C#.</summary>
    public static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var formD = s.Trim().ToLowerInvariant().Replace('đ', 'd').Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(formD.Length);
        foreach (var c in formD)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString().Normalize(System.Text.NormalizationForm.FormC);
    }

    /// <summary>Chuẩn hoá số điện thoại Việt Nam về dạng 0xxxxxxxxx.</summary>
    public static string? Phone(string? p)
    {
        var t = Trim(p)?.Replace(" ", "").Replace(".", "").Replace("-", "");
        if (t is null) return null;
        if (t.StartsWith("+84")) return "0" + t[3..];
        return t.StartsWith("84") && t.Length == 11 ? "0" + t[2..] : t;
    }

    public static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Che số giấy tờ / tài khoản, chỉ giữ 4 ký tự cuối.</summary>
    public static string? Mask(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Length <= 4 ? s : new string('•', Math.Min(s.Length - 4, 8)) + s[^4..];
}

public static class DataScopeExtensions
{
    /// <summary>Danh sách người phụ trách dạng Guid? để so với cột cho phép null (SalesUserId) trong truy vấn EF.</summary>
    public static List<Guid?>? AsNullable(this IReadOnlyCollection<Guid>? owners) => owners?.Select(x => (Guid?)x).ToList();
}
