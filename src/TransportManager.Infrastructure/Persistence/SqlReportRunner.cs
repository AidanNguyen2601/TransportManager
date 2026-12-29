using System.Data.Common;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TransportManager.Infrastructure.Persistence;

/// <summary>
/// Chạy SQL báo cáo động. Ba lớp bảo vệ:
/// 1. Giao dịch READ ONLY (không ghi được gì), luôn rollback.
/// 2. SET LOCAL ROLE qlvc_report: tài khoản chỉ có quyền SELECT trên các view trong schema report
///    (không thấy bảng người dùng, mật khẩu, nhật ký; không gọi được hàm chỉ dành cho superuser).
/// 3. statement_timeout 15 giây, đọc tối đa maxRows dòng.
/// </summary>
public sealed class SqlReportRunner(IAppDbFactory dbf) : ISqlReportRunner
{
    public const string Role = "qlvc_report";
    public const string Schema = "report";

    public async Task<ReportTable> RunAsync(string sql, IReadOnlyDictionary<string, object?> args, int maxRows, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            await Exec(conn, tx, $"SET TRANSACTION READ ONLY; SET LOCAL statement_timeout = '15s'; SET LOCAL search_path = {Schema}", ct);
            try { await Exec(conn, tx, $"SET LOCAL ROLE {Role}", ct); }
            catch (PostgresException e) when (e.SqlState is "22023" or "42704" or "42501")
            {
                throw new AppException("Chưa có tài khoản database chỉ đọc cho báo cáo động (role qlvc_report). Liên hệ quản trị hệ thống.");
            }

            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
            var cols = new List<ReportColumn>();
            var rows = new List<object?[]>();
            var truncated = false;
            try
            {
                await using var r = await cmd.ExecuteReaderAsync(ct);
                for (var i = 0; i < r.FieldCount; i++) cols.Add(new ReportColumn(r.GetName(i), r.GetName(i), KindOf(r.GetName(i), r.GetDataTypeName(i))));
                while (await r.ReadAsync(ct))
                {
                    if (rows.Count >= maxRows) { truncated = true; break; }
                    var row = new object?[r.FieldCount];
                    for (var i = 0; i < r.FieldCount; i++) row[i] = await r.IsDBNullAsync(i, ct) ? null : Read(r, i);
                    rows.Add(row);
                }
            }
            catch (PostgresException e)
            {
                throw new AppException(e.SqlState switch
                {
                    "57014" => "Câu lệnh chạy quá 15 giây. Thu hẹp điều kiện lọc hoặc kỳ báo cáo.",
                    "42501" => "Không có quyền đọc đối tượng này. Báo cáo động chỉ đọc được các bộ dữ liệu trong schema report.",
                    "25006" => "Báo cáo động chỉ được đọc dữ liệu, không được ghi.",
                    _ => $"Lỗi câu lệnh SQL: {e.MessageText}" + (e.Position > 0 ? $" (vị trí {e.Position})" : "")
                });
            }
            return new ReportTable("", cols, rows, null, truncated ? $"Chỉ hiển thị {maxRows:N0} dòng đầu." : null);
        }
        finally
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
    }

    public async Task<IReadOnlyList<DatasetInfo>> DatasetsAsync(CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT c.relname, obj_description(c.oid, 'pg_class'), a.attname, format_type(a.atttypid, a.atttypmod), col_description(c.oid, a.attnum)
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
            WHERE n.nspname = @s AND c.relkind IN ('v', 'm') ORDER BY c.relname, a.attnum
            """, conn);
        cmd.Parameters.AddWithValue("s", Schema);
        var list = new List<(string View, string? Desc, string Col, string Type)>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) list.Add((r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetString(2), r.GetString(3)));
        return list.GroupBy(x => (x.View, x.Desc)).Select(g => new DatasetInfo($"{Schema}.{g.Key.View}", g.Key.Desc, g.Select(x => (x.Col, x.Type)).ToList())).ToList();
    }

    private static async Task Exec(NpgsqlConnection c, DbTransaction tx, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, c, (NpgsqlTransaction)tx);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static object? Read(NpgsqlDataReader r, int i) => r.GetDataTypeName(i) switch
    {
        "date" => r.GetFieldValue<DateOnly>(i),
        "timestamp with time zone" => DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc),
        "timestamp without time zone" => r.GetDateTime(i),
        "numeric" => r.GetDecimal(i),
        "integer" => r.GetInt32(i),
        "bigint" => r.GetInt64(i),
        "smallint" => (int)r.GetInt16(i),
        "double precision" or "real" => r.GetDouble(i),
        "boolean" => r.GetBoolean(i),
        "uuid" => r.GetGuid(i),
        _ => r.GetValue(i)?.ToString()
    };

    /// <summary>Kiểu cột theo kiểu dữ liệu và tên cột (tiền, tỷ lệ).</summary>
    public static ColumnKind KindOf(string name, string type)
    {
        if (type == "date") return ColumnKind.Date;
        if (type.StartsWith("timestamp")) return ColumnKind.DateTime;
        if (type is not ("numeric" or "integer" or "bigint" or "smallint" or "double precision" or "real")) return ColumnKind.Text;
        var n = name.ToLowerInvariant();
        if (n.Contains("ty_le") || n.Contains("phan_tram") || n.EndsWith("_pct")) return ColumnKind.Percent;
        string[] money = ["tien", "doanh_thu", "chi_phi", "lai", "cuoc", "tong", "con_lai", "da_tra", "vat", "han_muc", "gia"];
        return type == "numeric" && money.Any(n.Contains) ? ColumnKind.Money : ColumnKind.Number;
    }
}
