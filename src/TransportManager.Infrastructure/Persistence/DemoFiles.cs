using System.IO.Compression;
using System.Text;

namespace TransportManager.Infrastructure.Persistence;

/// <summary>Tạo file mẫu hợp lệ (PDF một trang, ảnh PNG) cho dữ liệu dùng thử, không cần thư viện ngoài.</summary>
internal static class DemoFiles
{
    /// <summary>PDF một trang A4, chữ không dấu (font chuẩn Helvetica).</summary>
    public static byte[] Pdf(string title, params string[] lines)
    {
        static string Esc(string s) => new string(Strip(s).Select(c => c < 128 ? c : '?').ToArray()).Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        var text = new StringBuilder("BT /F1 18 Tf 60 780 Td (").Append(Esc(title)).Append(") Tj /F1 11 Tf");
        foreach (var l in lines) text.Append(" 0 -22 Td (").Append(Esc(l)).Append(") Tj");
        text.Append(" 0 -40 Td (Tai lieu mau - du lieu dung thu, khong co gia tri phap ly) Tj ET");
        var content = text.ToString();
        string[] objs =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        ];
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objs.Length; i++) { offsets.Add(sb.Length); sb.Append($"{i + 1} 0 obj\n{objs[i]}\nendobj\n"); }
        var xref = sb.Length;
        sb.Append($"xref\n0 {objs.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append($"{o:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objs.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>Ảnh PNG đơn giản (nền màu, khung, sọc) đại diện ảnh chụp giao hàng / hoá đơn.</summary>
    public static byte[] Png(int w, int h, (byte R, byte G, byte B) color, int seed)
    {
        var raw = new byte[(w * 3 + 1) * h];
        var r = new Random(seed);
        var stripe = r.Next(8, 20);
        for (var y = 0; y < h; y++)
        {
            var row = y * (w * 3 + 1);
            raw[row] = 0;
            for (var x = 0; x < w; x++)
            {
                var border = x < 4 || y < 4 || x >= w - 4 || y >= h - 4;
                var line = (y / stripe) % 4 == 1 && x > w / 8 && x < w * 7 / 8;
                var (cr, cg, cb) = border ? ((byte)60, (byte)60, (byte)60) : line ? ((byte)235, (byte)235, (byte)235) : color;
                raw[row + 1 + x * 3] = cr; raw[row + 2 + x * 3] = cg; raw[row + 3 + x * 3] = cb;
            }
        }
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BE(ihdr, 0, w); BE(ihdr, 4, h); ihdr[8] = 8; ihdr[9] = 2; // 8 bit, RGB
        Chunk(ms, "IHDR", ihdr);
        using (var z = new MemoryStream())
        {
            using (var zl = new ZLibStream(z, CompressionLevel.Optimal, true)) zl.Write(raw);
            Chunk(ms, "IDAT", z.ToArray());
        }
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    private static void BE(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; BE(len, 0, data.Length); s.Write(len);
        var td = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        s.Write(td);
        var crc = new byte[4]; BE(crc, 0, (int)Crc(td)); s.Write(crc);
    }

    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static uint Crc(byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data) c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    /// <summary>Bỏ dấu tiếng Việt cho chữ trong PDF mẫu.</summary>
    private static string Strip(string s)
    {
        var d = s.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        return new string(d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
    }
}
