namespace TransportManager.SharedKernel;

/// <summary>Kiểu dữ liệu cột: quyết định căn lề, định dạng số và định dạng ô Excel.</summary>
public enum ColumnKind { Text = 0, Number = 1, Money = 2, Percent = 3, Date = 4, DateTime = 5 }

public sealed record ReportColumn(string Key, string Title, ColumnKind Kind = ColumnKind.Text);

/// <summary>
/// Bảng kết quả báo cáo dùng chung: báo cáo chuẩn, báo cáo động (SQL), widget dashboard, xuất Excel.
/// Giá trị ô: string, số (int/long/decimal/double), DateOnly, DateTime (UTC) hoặc null.
/// </summary>
public sealed record ReportTable(string Title, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<object?[]> Rows, object?[]? Totals = null, string? Note = null)
{
    /// <summary>Tổng các cột số / tiền (cột đầu là nhãn "Tổng"). Cột tỷ lệ để trống vì cộng tỷ lệ không có nghĩa.</summary>
    public static object?[] SumRow(IReadOnlyList<ReportColumn> cols, IReadOnlyList<object?[]> rows, params (int Index, Func<object?[], object?> Value)[] computed)
    {
        var t = new object?[cols.Count];
        t[0] = "Tổng";
        for (var i = 1; i < cols.Count; i++)
            if (cols[i].Kind is ColumnKind.Number or ColumnKind.Money)
                t[i] = rows.Sum(r => r[i] switch { decimal d => d, int n => n, long l => l, double x => (decimal)x, _ => 0m });
        foreach (var (i, f) in computed) t[i] = f(t);
        return t;
    }

    public static decimal? Rate(decimal part, decimal whole) => whole == 0 ? null : Math.Round(part * 100 / whole, 1);
}

/// <summary>Một báo cáo trong danh mục báo cáo chuẩn.</summary>
public sealed record ReportDef(string Code, string Name, string Group, string Description, string Permission, bool UsesScope = false);

/// <summary>Một bộ dữ liệu (view trong schema report) cho báo cáo động.</summary>
public sealed record DatasetInfo(string Name, string? Description, IReadOnlyList<(string Column, string Type)> Columns);

/// <summary>
/// Chạy câu lệnh SELECT của báo cáo động: giao dịch chỉ đọc, tài khoản database chỉ thấy schema report,
/// giới hạn thời gian và số dòng. Cài đặt ở Infrastructure (Npgsql).
/// </summary>
public interface ISqlReportRunner
{
    Task<ReportTable> RunAsync(string sql, IReadOnlyDictionary<string, object?> args, int maxRows, CancellationToken ct = default);
    Task<IReadOnlyList<DatasetInfo>> DatasetsAsync(CancellationToken ct = default);
}
