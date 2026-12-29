using TransportManager.SharedKernel;
using MudBlazor;

namespace TransportManager.Web.Components.Shared;

/// <summary>Bố cục trang Tổng quan của một người (khoá ui.dashboard). Mặc định công ty: pref:ui.dashboard.</summary>
public sealed class DashLayout
{
    public List<DashWidget> Widgets { get; set; } = [];
}

/// <summary>Một widget: loại, tham số (mã báo cáo, id báo cáo động, nội dung ghi chú), độ rộng (cột trên 12), tiêu đề tự đặt.</summary>
public sealed class DashWidget
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Type { get; set; } = "";
    public string? Param { get; set; }
    public int Size { get; set; } = 6;
    public string? Title { get; set; }
}

public static class DashboardWidgets
{
    public const string Key = "ui.dashboard";
    public const string Kpi = "kpi", Todo = "todo", Running = "running", Trend = "trend", Report = "report", Custom = "custom", Links = "links", Note = "note";

    public static readonly IReadOnlyList<(int Value, string Name)> Sizes = [(3, "1/4 hàng"), (4, "1/3 hàng"), (6, "Nửa hàng"), (8, "2/3 hàng"), (12, "Cả hàng")];

    public sealed record Option(string Type, string? Param, string Title, string Description, string Icon, int Size);

    /// <summary>Widget dựng sẵn người dùng được dùng (theo quyền).</summary>
    public static List<Option> Builtins(ICurrentUser me)
    {
        bool Can(string p) => me.HasPermission(p);
        var list = new List<Option>();
        if (Can(Permissions.DispatchView) || Can(Permissions.ReportView)) list.Add(new(Kpi, null, "Chỉ số chính", "Chuyến đang chạy, đơn giao trong ngày, trễ hẹn, doanh thu, lãi gộp, đúng hẹn, phải thu.", Icons.Material.Outlined.Speed, 12));
        list.Add(new(Todo, null, "Việc cần xử lý", "Đơn chờ xác nhận, chờ xếp xe, chi phí chờ duyệt, giấy tờ sắp hết hạn...", Icons.Material.Outlined.Checklist, 6));
        if (Can(Permissions.OrderView)) list.Add(new(Running, null, "Đơn đang vận chuyển", "8 đơn đang chạy gần nhất, đánh dấu đơn trễ hẹn.", Icons.Material.Outlined.LocalShipping, 6));
        if (Can(Permissions.ReportView)) list.Add(new(Trend, null, "Doanh thu, chi phí 6 tháng", "Biểu đồ cột theo tháng.", Icons.Material.Outlined.BarChart, 6));
        list.Add(new(Links, null, "Lối tắt", "Các chức năng bạn được dùng.", Icons.Material.Outlined.Apps, 12));
        list.Add(new(Note, null, "Ghi chú", "Ghi chú riêng của bạn.", Icons.Material.Outlined.StickyNote2, 4));
        return list;
    }

    /// <summary>Bố cục mặc định của hệ thống (giống trang chủ trước khi có widget).</summary>
    public static DashLayout Default(ICurrentUser me)
    {
        var b = Builtins(me).ToDictionary(o => o.Type);
        var l = new DashLayout();
        void Add(string type, int size, string? param = null) => l.Widgets.Add(new DashWidget { Type = type, Size = size, Param = param });
        if (b.ContainsKey(Kpi)) Add(Kpi, 12);
        Add(Todo, b.ContainsKey(Running) ? 6 : 12);
        if (b.ContainsKey(Running)) Add(Running, 6);
        if (b.ContainsKey(Trend)) { Add(Trend, 6); Add(Report, 6, "sales.customer"); }
        return l;
    }

    public static string DefaultTitle(DashWidget w, Func<string?, string?> reportName) => w.Type switch
    {
        Kpi => "Chỉ số chính", Todo => "Việc cần xử lý", Running => "Đơn đang vận chuyển", Trend => "Doanh thu, chi phí 6 tháng",
        Links => "Lối tắt", Note => "Ghi chú", Report or Custom => reportName(w.Param) ?? "Báo cáo", _ => "Widget"
    };
}
