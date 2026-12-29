using System.Text.Json;
using TransportManager.SharedKernel;
using MudBlazor;

namespace TransportManager.Web.Components.Shared;

/// <summary>Diễn giải dòng nhật ký: tên loại dữ liệu, màu thao tác, các trường thay đổi.</summary>
public static class AuditText
{
    public sealed record Change(string Field, string? From, string? To, bool IsDiff);

    private static readonly Dictionary<string, string> Types = new()
    {
        ["Session"] = "Phiên đăng nhập", ["Attachment"] = "File đính kèm", ["Export"] = "Xuất dữ liệu",
        ["AppUser"] = "Người dùng", ["AppRole"] = "Vai trò", ["UserRole"] = "Gán vai trò",
        ["Department"] = "Phòng ban", ["Position"] = "Chức vụ", ["CatalogItem"] = "Danh mục", ["Partner"] = "Khách hàng / đối tác",
        ["Location"] = "Địa điểm", ["ExchangeRate"] = "Tỷ giá", ["SystemSetting"] = "Thiết lập",
        ["Statement"] = "Bảng kê", ["Payment"] = "Thanh toán",
        ["Vehicle"] = "Xe", ["Driver"] = "Tài xế", ["Trip"] = "Chuyến xe", ["TripStop"] = "Điểm dừng", ["DriverExpense"] = "Chi phí tài xế",
        ["FuelLog"] = "Nhiên liệu", ["Maintenance"] = "Bảo dưỡng",
        ["Shipment"] = "Lô quốc tế", ["ShipmentOrder"] = "Đơn trong lô", ["ShipContainer"] = "Container", ["ShipmentDocument"] = "Chứng từ",
        ["CustomsDeclaration"] = "Tờ khai hải quan",
        ["TransportOrder"] = "Đơn hàng", ["CargoLine"] = "Dòng hàng", ["OrderMilestone"] = "Mốc hành trình",
        ["RateCard"] = "Bảng giá", ["Quotation"] = "Báo giá", ["QuotationLine"] = "Dòng báo giá", ["Charge"] = "Doanh thu / chi phí",
    };

    public static string Type(string code) => Types.TryGetValue(code, out var n) ? n : code;

    public static Color ActionColor(string action) => action switch
    {
        AuditActions.Added => Color.Success,
        AuditActions.Modified => Color.Info,
        AuditActions.Deleted => Color.Error,
        AuditActions.LoginFailed or AuditActions.Locked => Color.Warning,
        AuditActions.Login or AuditActions.Logout => Color.Secondary,
        _ => Color.Default
    };

    /// <summary>Tách JSON thay đổi thành từng trường. Sửa: {trường: {from, to}}; thêm / xoá / thao tác khác: {trường: giá trị}.</summary>
    public static List<Change> Parse(string? json)
    {
        var list = new List<Change>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return [new Change("", null, Text(doc.RootElement), false)];
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var v = p.Value;
                if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("from", out var f) && v.TryGetProperty("to", out var t))
                    list.Add(new Change(p.Name, Text(f), Text(t), true));
                else list.Add(new Change(p.Name, null, Text(v), false));
            }
        }
        catch (JsonException) { list.Add(new Change("", null, json, false)); }
        return list;
    }

    /// <summary>Tóm tắt một dòng cho lưới.</summary>
    public static string Summary(string? json, int max = 3)
    {
        var c = Parse(json);
        if (c.Count == 0) return "";
        var parts = c.Take(max).Select(x => x.IsDiff ? $"{x.Field}: {Cut(x.From)} → {Cut(x.To)}" : string.IsNullOrEmpty(x.Field) ? Cut(x.To) : $"{x.Field}: {Cut(x.To)}");
        return string.Join("; ", parts) + (c.Count > max ? $"; … (+{c.Count - max})" : "");
    }

    private static string Cut(string? s) => s is null ? "∅" : s.Length > 40 ? s[..40] + "…" : s;

    private static string? Text(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => e.GetString(),
        _ => e.GetRawText()
    };
}
