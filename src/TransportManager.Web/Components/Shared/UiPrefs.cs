using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TransportManager.Modules.Core.Application;
using TransportManager.SharedKernel;
using MudBlazor;

namespace TransportManager.Web.Components.Shared;

/// <summary>Cấu hình giao diện của một người dùng (lưu JSON ở core.user_preferences, khoá ui.appearance).</summary>
public sealed class Appearance
{
    /// <summary>Vị trí menu chính: left | right | top | bottom.</summary>
    public string Menu { get; set; } = "left";
    /// <summary>Màu chủ đạo dạng #RRGGBB.</summary>
    public string Primary { get; set; } = DefaultPrimary;
    public string Font { get; set; } = "Segoe UI";
    /// <summary>Cỡ chữ gốc (px), mọi kích thước khác tính theo cỡ này.</summary>
    public int FontSize { get; set; } = 16;
    /// <summary>Ngôn ngữ đã chọn: vi | en; null = theo cookie của trình duyệt (chọn ở trang đăng nhập).</summary>
    public string? Lang { get; set; }
    /// <summary>light | dark | system (theo hệ điều hành).</summary>
    public string Mode { get; set; } = "light";

    public const string DefaultPrimary = "#1565C0";

    public static readonly IReadOnlyList<(string Value, string Name)> Menus = [("left", "Bên trái"), ("right", "Bên phải"), ("top", "Trên cùng"), ("bottom", "Dưới cùng")];
    public static readonly IReadOnlyList<(string Value, string Name)> Modes = [("light", "Sáng"), ("dark", "Tối"), ("system", "Theo máy tính")];
    public static readonly IReadOnlyList<(int Value, string Name)> Sizes = [(14, "Nhỏ"), (16, "Vừa"), (17, "Lớn"), (18, "Rất lớn")];
    public static readonly IReadOnlyList<(string Value, string Name)> Fonts =
    [
        ("Segoe UI", "Segoe UI (mặc định)"), ("Roboto", "Roboto"), ("Arial", "Arial"), ("Tahoma", "Tahoma"),
        ("Verdana", "Verdana"), ("Calibri", "Calibri"), ("Georgia", "Georgia (có chân)"), ("Times New Roman", "Times New Roman (có chân)"),
    ];
    public static readonly IReadOnlyList<(string Value, string Name)> Colors =
    [
        ("#1565C0", "Xanh dương"), ("#00838F", "Xanh ngọc"), ("#2E7D32", "Xanh lá"), ("#5E35B1", "Tím"),
        ("#AD1457", "Hồng"), ("#C62828", "Đỏ"), ("#E65100", "Cam"), ("#37474F", "Xám than"),
    ];

    private static readonly Regex Hex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    public Appearance Clone() => (Appearance)MemberwiseClone();

    /// <summary>Đưa giá trị lạ (JSON cũ, sửa tay) về giá trị hợp lệ.</summary>
    public Appearance Normalize()
    {
        if (!Menus.Any(x => x.Value == Menu)) Menu = "left";
        if (!Modes.Any(x => x.Value == Mode)) Mode = "light";
        if (!Fonts.Any(x => x.Value == Font)) Font = "Segoe UI";
        if (!Sizes.Any(x => x.Value == FontSize)) FontSize = 16;
        if (Primary is null || !Hex.IsMatch(Primary)) Primary = DefaultPrimary;
        if (Lang is not (null or "vi" or "en")) Lang = null;
        return this;
    }

    public bool IsDark(bool systemDark) => Mode == "dark" || (Mode == "system" && systemDark);
}

/// <summary>Trạng thái menu chính: thu nhỏ còn biểu tượng, các nhóm đang thu gọn.</summary>
public sealed class NavState
{
    public bool Mini { get; set; }
    public HashSet<string> Collapsed { get; set; } = [];
}

/// <summary>
/// Cấu hình giao diện của phiên hiện tại (một phiên Blazor = một đối tượng).
/// Trang Giao diện đổi thì MainLayout vẽ lại ngay qua sự kiện Changed.
/// </summary>
public sealed class UiPrefs(PreferenceService prefs, ILogger<UiPrefs> log)
{
    public const string AppearanceKey = "ui.appearance";
    public const string NavKey = "ui.nav";
    public static string GridKey(string gridId) => "grid." + gridId;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, string?> _cache = [];
    private Appearance? _company;

    public Appearance Appearance { get; private set; } = new();
    public NavState Nav { get; private set; } = new();
    public bool Loaded { get; private set; }
    public event Action? Changed;

    public async Task LoadAsync()
    {
        if (Loaded) return;
        try
        {
            _company = Parse<Appearance>(await prefs.GetCompanyAsync(AppearanceKey))?.Normalize();
            Appearance = Parse<Appearance>(await prefs.GetAsync(AppearanceKey))?.Normalize() ?? _company?.Clone() ?? new();
            Nav = Parse<NavState>(await prefs.GetAsync(NavKey)) ?? new();
        }
        catch (Exception ex) { log.LogWarning(ex, "Không đọc được cấu hình giao diện, dùng mặc định"); }
        Loaded = true;
    }

    /// <summary>Áp dụng thử (chưa lưu).</summary>
    public void Preview(Appearance a) { Appearance = a.Clone().Normalize(); Changed?.Invoke(); }

    public async Task SaveAppearanceAsync(Appearance a)
    {
        var v = a.Clone().Normalize();
        await prefs.SetAsync(AppearanceKey, JsonSerializer.Serialize(v, Json));
        Appearance = v;
        Changed?.Invoke();
    }

    /// <summary>Bỏ cấu hình riêng, dùng lại mặc định của công ty (hoặc của hệ thống).</summary>
    public async Task<Appearance> ResetAppearanceAsync()
    {
        await prefs.SetAsync(AppearanceKey, null);
        Appearance = _company?.Clone() ?? new();
        Changed?.Invoke();
        return Appearance.Clone();
    }

    public Appearance? CompanyDefault => _company?.Clone();

    public async Task SetCompanyDefaultAsync(Appearance? a)
    {
        var v = a?.Clone().Normalize();
        await prefs.SetCompanyAsync(AppearanceKey, v is null ? null : JsonSerializer.Serialize(v, Json));
        _company = v;
    }

    /// <summary>Lưu trạng thái menu; lỗi chỉ ghi log (không làm phiền người dùng).</summary>
    public async Task SaveNavAsync()
    {
        Changed?.Invoke();
        try { await prefs.SetAsync(NavKey, JsonSerializer.Serialize(Nav, Json)); }
        catch (Exception ex) { log.LogWarning(ex, "Không lưu được trạng thái menu"); }
    }

    public async Task<T?> GetAsync<T>(string key) where T : class
    {
        if (!_cache.TryGetValue(key, out var raw))
        {
            try { raw = await prefs.GetAsync(key); }
            catch (Exception ex) { log.LogWarning(ex, "Không đọc được cấu hình {Key}", key); raw = null; }
            _cache[key] = raw;
        }
        return Parse<T>(raw);
    }

    /// <summary>Lưu cấu hình theo khoá (null = xoá). Lỗi chỉ ghi log.</summary>
    public async Task SetAsync<T>(string key, T? value) where T : class
    {
        var raw = value is null ? null : JsonSerializer.Serialize(value, Json);
        _cache[key] = raw;
        try { await prefs.SetAsync(key, raw); }
        catch (Exception ex) { log.LogWarning(ex, "Không lưu được cấu hình {Key}", key); }
    }

    private static T? Parse<T>(string? raw) where T : class
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try { return JsonSerializer.Deserialize<T>(raw, Json); }
        catch (JsonException) { return null; }
    }
}

/// <summary>Dựng theme MudBlazor từ cấu hình giao diện.</summary>
public static class ThemeFactory
{
    public static MudTheme Build(Appearance a)
    {
        var p = a.Primary;
        string[] fonts = [.. new[] { a.Font, "Segoe UI", "Roboto", "Helvetica Neue", "Arial", "sans-serif" }.Distinct()];
        var t = new MudTheme
        {
            PaletteLight = new PaletteLight
            {
                Primary = p, Secondary = "#00897B", Tertiary = "#E65100",
                AppbarBackground = Mix(p, "#000000", .45), AppbarText = "#FFFFFF",
                Background = "#F4F6F9", BackgroundGray = "#EEF1F5", Surface = "#FFFFFF", DrawerBackground = "#FFFFFF",
                TextPrimary = "#1F2937", TextSecondary = "#5B6472", Divider = "#E3E7ED", LinesDefault = "#E3E7ED", TableLines = "#E3E7ED"
            },
            PaletteDark = new PaletteDark
            {
                Primary = Mix(p, "#FFFFFF", .3), Secondary = "#4DB6AC", Tertiary = "#FFB74D",
                AppbarBackground = "#10151C", AppbarText = "#E5E7EB",
                Background = "#0E1318", BackgroundGray = "#1A2129", Surface = "#161C23", DrawerBackground = "#131920",
                DrawerText = "#D1D5DB", DrawerIcon = "#9CA3AF", TextPrimary = "#E5E7EB", TextSecondary = "#9CA3AF",
                Divider = "#29313B", LinesDefault = "#29313B", LinesInputs = "#3A4350", TableLines = "#29313B", ActionDefault = "#AEB4BD"
            },
            Typography = new Typography { Default = new DefaultTypography { FontFamily = fonts, FontSize = ".875rem" } },
            LayoutProperties = new LayoutProperties
            {
                DefaultBorderRadius = "6px", DrawerWidthLeft = "250px", DrawerWidthRight = "250px",
                DrawerMiniWidthLeft = "56px", DrawerMiniWidthRight = "56px"
            }
        };
        var ty = t.Typography;
        foreach (var x in new BaseTypography[] { ty.H1, ty.H2, ty.H3, ty.H4, ty.H5, ty.H6, ty.Subtitle1, ty.Subtitle2, ty.Body1, ty.Body2, ty.Button, ty.Caption, ty.Overline })
            x.FontFamily = fonts;
        return t;
    }

    /// <summary>Trộn hai màu #RRGGBB: amount = 0 giữ nguyên màu a, 1 thành màu b.</summary>
    public static string Mix(string a, string b, double amount)
    {
        static (int R, int G, int B) P(string h) => (int.Parse(h[1..3], NumberStyles.HexNumber), int.Parse(h[3..5], NumberStyles.HexNumber), int.Parse(h[5..7], NumberStyles.HexNumber));
        var (r1, g1, b1) = P(a); var (r2, g2, b2) = P(b);
        int M(int x, int y) => (int)Math.Round(x + (y - x) * amount);
        return $"#{M(r1, r2):X2}{M(g1, g2):X2}{M(b1, b2):X2}";
    }
}

// ============================== LƯỚI ==============================

/// <summary>Cấu hình một lưới của một người dùng.</summary>
public sealed class GridState
{
    public int PageSize { get; set; }
    /// <summary>Thứ tự cột (mã cột). Cột chưa có trong danh sách đứng sau theo thứ tự khai báo.</summary>
    public List<string> Order { get; set; } = [];
    /// <summary>Cột mặc định hiện mà người dùng đã ẩn.</summary>
    public HashSet<string> Hidden { get; set; } = [];
    /// <summary>Cột mặc định ẩn mà người dùng đã bật.</summary>
    public HashSet<string> Shown { get; set; } = [];
    /// <summary>Độ rộng cột (px) sau khi người dùng kéo.</summary>
    public Dictionary<string, int> Widths { get; set; } = [];
}

public readonly record struct GridPage(int Page, int Size);

// ============================== MENU CHÍNH ==============================

public sealed record NavItem(string Title, string Href, string Icon);
public sealed record NavGroup(string Key, string Title, string Icon, IReadOnlyList<NavItem> Items);

/// <summary>Cấu trúc menu theo quyền. Một nguồn cho menu dọc (trái/phải), menu trên cùng và menu thu nhỏ.</summary>
public static class NavMenu
{
    public static readonly NavItem Home = new("Tổng quan", "/", Icons.Material.Outlined.Dashboard);

    public static List<NavGroup> Build(ICurrentUser me)
    {
        bool Can(string p) => me.HasPermission(p);
        bool Any(params string[] ps) => ps.Any(me.HasPermission);
        var groups = new List<NavGroup>();
        void Add(string key, string title, string icon, params NavItem?[] items)
        {
            var list = items.OfType<NavItem>().ToList();
            if (list.Count > 0) groups.Add(new NavGroup(key, title, icon, list));
        }
        NavItem? If(bool ok, string title, string href, string icon) => ok ? new NavItem(title, href, icon) : null;

        Add("sales", "Kinh doanh", Icons.Material.Outlined.Storefront,
            If(Can(Permissions.OrderView), "Đơn hàng", "/orders", Icons.Material.Outlined.Inventory2),
            If(Can(Permissions.SalesView), "Báo giá", "/quotes", Icons.Material.Outlined.RequestQuote),
            If(Can(Permissions.SalesView), "Bảng giá", "/rates", Icons.Material.Outlined.PriceChange),
            If(Any(Permissions.PartnerManage, Permissions.SalesView, Permissions.FinanceView), "Khách hàng & đối tác", "/partners", Icons.Material.Outlined.Handshake));
        Add("transport", "Vận tải", Icons.Material.Outlined.LocalShipping,
            If(Can(Permissions.DispatchView), "Điều phối", "/dispatch", Icons.Material.Outlined.AltRoute),
            If(Can(Permissions.DispatchView), "Chuyến xe", "/trips", Icons.Material.Outlined.LocalShipping),
            If(Can(Permissions.DispatchView), "Chi phí tài xế", "/expenses", Icons.Material.Outlined.Receipt),
            If(Any(Permissions.DispatchView, Permissions.FleetManage), "Đội xe & tài xế", "/fleet", Icons.Material.Outlined.DirectionsCar));
        Add("forwarding", "Quốc tế", Icons.Material.Outlined.Public,
            If(Can(Permissions.ForwardingView), "Lô hàng quốc tế", "/shipments", Icons.Material.Outlined.DirectionsBoat));
        Add("finance", "Tài chính", Icons.Material.Outlined.AccountBalance,
            If(Can(Permissions.FinanceView), "Phải thu", "/finance/receivable", Icons.Material.Outlined.CallReceived),
            If(Can(Permissions.FinanceView), "Phải trả", "/finance/payable", Icons.Material.Outlined.CallMade),
            If(Can(Permissions.FinanceView), "Thanh toán", "/finance/payments", Icons.Material.Outlined.Payments),
            If(Any(Permissions.FinanceView, Permissions.ReportView), "Tuổi nợ", "/finance/ageing", Icons.Material.Outlined.HourglassBottom),
            If(Any(Permissions.ReportView, Permissions.FinanceView), "Báo cáo", "/reports", Icons.Material.Outlined.BarChart));
        Add("setup", "Thiết lập", Icons.Material.Outlined.Settings,
            new NavItem("Hướng dẫn sử dụng", "/help", Icons.Material.Outlined.MenuBook),
            new NavItem("Danh mục & công ty", "/catalog", Icons.Material.Outlined.Tune),
            new NavItem("Giao diện", "/settings/appearance", Icons.Material.Outlined.Palette),
            If(Can(Permissions.AdminUsers), "Nhân viên", "/admin/users", Icons.Material.Outlined.ManageAccounts),
            If(Can(Permissions.AdminRoles), "Vai trò & quyền", "/admin/roles", Icons.Material.Outlined.AdminPanelSettings),
            If(Can(Permissions.AdminAudit), "Nhật ký thao tác", "/admin/audit", Icons.Material.Outlined.History));
        return groups;
    }

    /// <summary>Phím tắt (Alt + phím). Mã phím theo KeyboardEvent.code để không phụ thuộc bộ gõ.</summary>
    public static readonly IReadOnlyList<(string Keys, string What)> Shortcuts =
    [
        ("Alt + M", "Thu nhỏ / mở rộng menu chính"),
        ("Alt + [", "Thu gọn tất cả nhóm menu"),
        ("Alt + ]", "Mở rộng tất cả nhóm menu"),
        ("Alt + T", "Đổi giao diện sáng / tối"),
        ("Alt + /", "Xem danh sách phím tắt"),
    ];
}
