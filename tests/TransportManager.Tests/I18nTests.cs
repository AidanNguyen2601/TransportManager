using System.Text.Json;
using System.Text.RegularExpressions;

namespace TransportManager.Tests;

/// <summary>Từ điển tiếng Anh (wwwroot/i18n/en.json) dùng cho giao diện song ngữ.</summary>
public class I18nTests
{
    private static string DictPath()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "src", "TransportManager.Web", "wwwroot", "i18n", "en.json");
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException("Không tìm thấy en.json");
    }

    [Fact]
    public void Tu_dien_hop_le_va_du_cac_muc_chinh()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(DictPath()));
        var exact = doc.RootElement.GetProperty("exact").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
        Assert.True(exact.Count > 1000);
        Assert.All(exact, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"Thiếu bản dịch: {kv.Key}"));
        // menu chính, nút thường dùng, trạng thái
        foreach (var k in new[] { "Kinh doanh", "Đơn hàng", "Báo cáo", "Lưu", "Huỷ", "Đã giao", "Doanh thu", "Nhật ký thao tác", "Giao diện" })
            Assert.True(exact.ContainsKey(k), $"Thiếu: {k}");

        foreach (var p in doc.RootElement.GetProperty("patterns").EnumerateArray())
        {
            var re = new Regex(p[0].GetString()!);
            var groups = re.GetGroupNumbers().Max();
            foreach (Match m in Regex.Matches(p[1].GetString()!, @"\{t?(\d)\}"))
                Assert.True(int.Parse(m.Groups[1].Value) <= groups, $"Mẫu {p[0]} dùng nhóm không tồn tại");
        }
    }
}
