using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using TransportManager.SharedKernel;

namespace TransportManager.Web.Api;

/// <summary>
/// Ghi bảng báo cáo ra file Excel (.xlsx, chuẩn Office Open XML) không cần thư viện ngoài.
/// Số giữ dạng số (cộng, lọc được trong Excel), ngày giờ đổi sang giờ Việt Nam.
/// </summary>
public static class Excel
{
    // id kiểu ô trong styles.xml
    private const int SText = 0, SHeader = 1, SInt = 2, SMoney = 3, SDec = 4, SPercent = 5, SDate = 6, SDateTime = 7, STotal = 8, STotalNum = 9, STitle = 10;

    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static byte[] Write(ReportTable t)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Add(zip, "[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");
            Add(zip, "_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Add(zip, "xl/workbook.xml", $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{Esc(SheetName(t.Title))}" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Add(zip, "xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Add(zip, "xl/styles.xml", Styles);
            Add(zip, "xl/worksheets/sheet1.xml", Sheet(t));
        }
        return ms.ToArray();
    }

    private static string Sheet(ReportTable t)
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        var head = string.IsNullOrEmpty(t.Note) ? 2 : 3; // dòng tiêu đề cột (đánh số từ 1)
        sb.Append($"""<sheetViews><sheetView workbookViewId="0"><pane ySplit="{head}" topLeftCell="A{head + 1}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        sb.Append("<cols>");
        for (var i = 0; i < t.Columns.Count; i++)
        {
            var len = Math.Max(t.Columns[i].Title.Length, t.Rows.Take(200).Select(r => Text(r[i], t.Columns[i].Kind).Length).DefaultIfEmpty(0).Max());
            sb.Append(CultureInfo.InvariantCulture, $"""<col min="{i + 1}" max="{i + 1}" width="{Math.Clamp(len + 3, 8, 60)}" customWidth="1"/>""");
        }
        sb.Append("</cols><sheetData>");
        var row = 1;
        sb.Append($"""<row r="{row}">"""); Str(sb, 0, row, t.Title, STitle); sb.Append("</row>"); row++;
        if (!string.IsNullOrEmpty(t.Note)) { sb.Append($"""<row r="{row}">"""); Str(sb, 0, row, t.Note!, SText); sb.Append("</row>"); row++; }
        sb.Append($"""<row r="{row}">""");
        for (var i = 0; i < t.Columns.Count; i++) Str(sb, i, row, t.Columns[i].Title, SHeader);
        sb.Append("</row>"); row++;
        foreach (var r in t.Rows) { Row(sb, t.Columns, r, row, false); row++; }
        if (t.Totals is { } tot) Row(sb, t.Columns, tot, row, true);
        sb.Append("</sheetData>");
        if (t.Rows.Count > 0) sb.Append($"""<autoFilter ref="A{head}:{Col(t.Columns.Count - 1)}{head + t.Rows.Count}"/>""");
        sb.Append("</worksheet>");
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, IReadOnlyList<ReportColumn> cols, object?[] r, int row, bool total)
    {
        sb.Append($"""<row r="{row}">""");
        for (var i = 0; i < cols.Count && i < r.Length; i++)
        {
            var v = r[i];
            if (v is null) { if (total) sb.Append($"""<c r="{Col(i)}{row}" s="{STotal}"/>"""); continue; }
            var kind = cols[i].Kind;
            switch (v)
            {
                case DateOnly d: Num(sb, i, row, d.ToDateTime(TimeOnly.MinValue).ToOADate(), SDate); break;
                case DateTime dt: Num(sb, i, row, VnTime.ToLocal(DateTime.SpecifyKind(dt, DateTimeKind.Utc)).ToOADate(), SDateTime); break;
                case int or long or decimal or double or float or short:
                    var x = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                    var style = kind == ColumnKind.Percent ? SPercent : total ? STotalNum : kind switch { ColumnKind.Money => SMoney, _ => v is int or long or short ? SInt : SDec };
                    Num(sb, i, row, kind == ColumnKind.Percent ? x / 100 : x, style);
                    break;
                case bool b: Str(sb, i, row, b ? "Có" : "Không", total ? STotal : SText); break;
                default: Str(sb, i, row, v.ToString() ?? "", total ? STotal : SText); break;
            }
        }
        sb.Append("</row>");
    }

    private static void Str(StringBuilder sb, int col, int row, string s, int style) =>
        sb.Append($"""<c r="{Col(col)}{row}" t="inlineStr" s="{style}"><is><t xml:space="preserve">{Esc(s)}</t></is></c>""");

    private static void Num(StringBuilder sb, int col, int row, double v, int style) =>
        sb.Append(CultureInfo.InvariantCulture, $"""<c r="{Col(col)}{row}" s="{style}"><v>{v.ToString("R", CultureInfo.InvariantCulture)}</v></c>""");

    /// <summary>Chuỗi hiển thị (dùng để ước độ rộng cột và cho bảng trên web).</summary>
    public static string Text(object? v, ColumnKind kind) => v switch
    {
        null => "",
        DateOnly d => d.ToString("dd/MM/yyyy"),
        DateTime dt => VnTime.ToLocal(DateTime.SpecifyKind(dt, DateTimeKind.Utc)).ToString("HH:mm dd/MM/yyyy"),
        decimal or double or float when kind == ColumnKind.Percent => $"{Convert.ToDecimal(v):0.#}%",
        int or long or short => Convert.ToInt64(v).ToString("N0"),
        decimal or double or float when kind == ColumnKind.Money => Convert.ToDecimal(v).ToString("N0"),
        decimal or double or float => Convert.ToDecimal(v).ToString("#,0.##"),
        bool b => b ? "Có" : "Không",
        _ => v.ToString() ?? ""
    };

    private static string Col(int i) { var s = ""; for (i++; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s; return s; }

    private static string Esc(string s)
    {
        // bỏ ký tự điều khiển không hợp lệ trong XML
        var clean = new string(s.Where(c => c is '\t' or '\n' or '\r' || c >= ' ').ToArray());
        return SecurityElement.Escape(clean) ?? "";
    }

    private static string SheetName(string title)
    {
        var s = new string(title.Where(c => !"[]:*?/\\".Contains(c)).ToArray()).Trim();
        return string.IsNullOrEmpty(s) ? "Bao cao" : s.Length > 31 ? s[..31] : s;
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        using var w = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    /// <summary>Tên file an toàn: bỏ dấu, khoảng trắng thành gạch dưới.</summary>
    public static string FileName(string title, string suffix) =>
        $"{new string(TextUtil.Normalize(title).Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_')}_{suffix}.xlsx";

    private const string Styles = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="4"><numFmt numFmtId="164" formatCode="#,##0"/><numFmt numFmtId="165" formatCode="0.0%"/><numFmt numFmtId="166" formatCode="dd/mm/yyyy"/><numFmt numFmtId="167" formatCode="hh:mm dd/mm/yyyy"/></numFmts><fonts count="3"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="14"/><name val="Calibri"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFE8EEF6"/></patternFill></fill></fills><borders count="2"><border/><border><top style="thin"/></border></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="11"><xf/><xf fontId="1" fillId="2" applyFont="1" applyFill="1"/><xf numFmtId="3" applyNumberFormat="1"/><xf numFmtId="164" applyNumberFormat="1"/><xf numFmtId="4" applyNumberFormat="1"/><xf numFmtId="165" applyNumberFormat="1"/><xf numFmtId="166" applyNumberFormat="1"/><xf numFmtId="167" applyNumberFormat="1"/><xf fontId="1" borderId="1" applyFont="1" applyBorder="1"/><xf numFmtId="164" fontId="1" borderId="1" applyNumberFormat="1" applyFont="1" applyBorder="1"/><xf fontId="2" applyFont="1"/></cellXfs></styleSheet>""";
}
