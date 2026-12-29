using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Core.Application;

public sealed record ReportParam(string Name, string Label, string Type = "text");
public sealed record CustomReportItem(Guid Id, string Name, string Group, string? Description, bool IsActive, int ParamCount, List<Guid> ViewRoleIds, DateTime? UpdatedAt);

public sealed class CustomReportEdit
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
    public string Group { get; set; } = "Báo cáo động";
    public string? Description { get; set; }
    public string Sql { get; set; } = "";
    public List<ReportParam> Params { get; set; } = [];
    public List<Guid> ViewRoleIds { get; set; } = [];
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Báo cáo động bằng SQL. Chỉ người có quyền report.design viết / sửa câu lệnh; người xem chạy báo cáo đã lưu.
/// Người dùng bị giới hạn phạm vi dữ liệu chỉ xem được báo cáo có cột sales_user_id (hệ thống lọc theo cột này).
/// </summary>
public sealed partial class CustomReportService(IAppDbFactory dbf, ICurrentUser me, ISqlReportRunner runner, IDataScope scope)
{
    public const int MaxRows = 5000;
    public const int MaxSqlLength = 20_000;
    public const string ScopeColumn = "sales_user_id";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static readonly IReadOnlyList<(string Value, string Name)> ParamTypes = [("date", "Ngày"), ("text", "Chữ"), ("number", "Số")];

    [GeneratedRegex(@"(?<![:@\w])@([a-zA-Z_][a-zA-Z0-9_]*)")]
    private static partial Regex ParamRegex();

    // ---------- kiểm tra câu lệnh ----------

    /// <summary>Một câu SELECT / WITH duy nhất. Không ghi được vì chạy trong giao dịch chỉ đọc; kiểm tra ở đây để báo lỗi sớm, dễ hiểu.</summary>
    public static string Normalize(string? sql)
    {
        var s = (sql ?? "").Trim();
        while (s.EndsWith(';')) s = s[..^1].TrimEnd();
        if (s.Length == 0) throw new ValidationException("Nhập câu lệnh SQL.");
        if (s.Length > MaxSqlLength) throw new ValidationException($"Câu lệnh quá dài (tối đa {MaxSqlLength:N0} ký tự).");
        var body = StripComments(s).TrimStart();
        if (!Regex.IsMatch(body, @"^(select|with)\b", RegexOptions.IgnoreCase)) throw new ValidationException("Báo cáo động chỉ dùng câu lệnh SELECT (hoặc WITH ... SELECT).");
        if (StripStrings(body).Contains(';')) throw new ValidationException("Chỉ được một câu lệnh (bỏ dấu ; ở giữa).");
        return s;
    }

    private static string StripComments(string s) => Regex.Replace(Regex.Replace(s, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"--[^\n]*", " ");
    private static string StripStrings(string s) => Regex.Replace(s, @"'([^']|'')*'", "''");

    /// <summary>Tham số trong câu lệnh (@tu_ngay...), giữ thứ tự xuất hiện. Tên có "ngay" mặc định kiểu ngày.</summary>
    public static List<ReportParam> DetectParams(string sql, IEnumerable<ReportParam>? existing = null)
    {
        var old = (existing ?? []).ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        return ParamRegex().Matches(StripStrings(StripComments(sql ?? ""))).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => old.TryGetValue(n, out var p) ? p with { Name = n } : new ReportParam(n, Label(n), n.Contains("ngay", StringComparison.OrdinalIgnoreCase) ? "date" : "text")).ToList();
    }

    private static string Label(string n) => n.ToLowerInvariant() switch
    {
        "tu_ngay" => "Từ ngày", "den_ngay" => "Đến ngày", "khach_hang" => "Khách hàng", _ => char.ToUpperInvariant(n[0]) + n[1..].Replace('_', ' ')
    };

    /// <summary>Đổi giá trị nhập (chuỗi) sang kiểu của tham số.</summary>
    public static Dictionary<string, object?> Args(IReadOnlyList<ReportParam> ps, IReadOnlyDictionary<string, string?> input)
    {
        var d = new Dictionary<string, object?>();
        foreach (var p in ps)
        {
            var raw = input.TryGetValue(p.Name, out var v) ? v?.Trim() : null;
            d[p.Name] = string.IsNullOrEmpty(raw) ? null : p.Type switch
            {
                "date" => DateOnly.TryParseExact(raw, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : throw new ValidationException($"{p.Label}: ngày không hợp lệ."),
                "number" => decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : throw new ValidationException($"{p.Label}: số không hợp lệ."),
                _ => raw
            };
            if (d[p.Name] is null) throw new ValidationException($"Nhập {p.Label}.");
        }
        return d;
    }

    // ---------- danh sách, thiết kế ----------

    private async Task<HashSet<Guid>> MyRolesAsync(IAppDb db, CancellationToken ct)
    {
        var uid = me.RequireUserId();
        return [.. await db.Set<UserRole>().Where(r => r.UserId == uid).Select(r => r.RoleId).ToListAsync(ct)];
    }

    private static bool Visible(CustomReport r, HashSet<Guid> roles, bool designer) => designer || (r.IsActive && (r.ViewRoleIds.Count == 0 || r.ViewRoleIds.Any(roles.Contains)));

    /// <summary>Báo cáo động người dùng được xem (người thiết kế thấy tất cả, kể cả đang tắt).</summary>
    public async Task<List<CustomReportItem>> ListAsync(CancellationToken ct = default)
    {
        if (!me.HasPermission(Permissions.ReportView) && !me.HasPermission(Permissions.ReportDesign)) return [];
        await using var db = dbf.Create();
        var roles = await MyRolesAsync(db, ct);
        var designer = me.HasPermission(Permissions.ReportDesign);
        var all = await db.Set<CustomReport>().AsNoTracking().OrderBy(r => r.Group).ThenBy(r => r.Name).ToListAsync(ct);
        return all.Where(r => Visible(r, roles, designer))
            .Select(r => new CustomReportItem(r.Id, r.Name, r.Group, r.Description, r.IsActive, Params(r).Count, r.ViewRoleIds, r.UpdatedAt ?? r.CreatedAt)).ToList();
    }

    public async Task<CustomReportEdit> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var r = await LoadAsync(db, id, ct);
        return new CustomReportEdit { Id = r.Id, Name = r.Name, Group = r.Group, Description = r.Description, Sql = me.HasPermission(Permissions.ReportDesign) ? r.Sql : "", Params = Params(r), ViewRoleIds = [.. r.ViewRoleIds], IsActive = r.IsActive };
    }

    public async Task<Guid> SaveAsync(CustomReportEdit m, CancellationToken ct = default)
    {
        me.Require(Permissions.ReportDesign);
        new Guard().NotEmpty(m.Name, "Name", "Tên báo cáo").MaxLength(m.Name, 200, "Name", "Tên báo cáo").MaxLength(m.Group, 100, "Group", "Nhóm").ThrowIfInvalid();
        var sql = Normalize(m.Sql);
        var ps = DetectParams(sql, m.Params).Select(p => p with { Label = string.IsNullOrWhiteSpace(p.Label) ? Label(p.Name) : p.Label.Trim(), Type = ParamTypes.Any(t => t.Value == p.Type) ? p.Type : "text" }).ToList();
        await using var db = dbf.Create();
        var e = m.Id is { } id ? await db.Set<CustomReport>().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("báo cáo") : null;
        if (e is null) { e = new CustomReport(); db.Set<CustomReport>().Add(e); }
        e.Name = m.Name.Trim(); e.Group = string.IsNullOrWhiteSpace(m.Group) ? "Báo cáo động" : m.Group.Trim(); e.Description = TextUtil.Trim(m.Description);
        e.Sql = sql; e.ParamsJson = JsonSerializer.Serialize(ps, Json); e.ViewRoleIds = [.. m.ViewRoleIds.Distinct()]; e.IsActive = m.IsActive;
        await db.SaveChangesAsync(ct);
        return e.Id;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        me.Require(Permissions.ReportDesign);
        await using var db = dbf.Create();
        var e = await db.Set<CustomReport>().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("báo cáo");
        db.Set<CustomReport>().Remove(e);
        await db.SaveChangesAsync(ct);
    }

    public Task<IReadOnlyList<DatasetInfo>> DatasetsAsync(CancellationToken ct = default)
    {
        me.Require(Permissions.ReportDesign);
        return runner.DatasetsAsync(ct);
    }

    // ---------- chạy ----------

    public async Task<ReportTable> RunAsync(Guid id, IReadOnlyDictionary<string, string?> input, CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        var r = await LoadAsync(db, id, ct);
        var ps = Params(r);
        var t = await ExecuteAsync(r.Sql, Args(ps, input), ct);
        return t with { Title = r.Name, Note = Join(Describe(ps, input), t.Note) };
    }

    /// <summary>Chạy thử khi thiết kế (chưa lưu).</summary>
    public async Task<ReportTable> PreviewAsync(string sql, IReadOnlyList<ReportParam> ps, IReadOnlyDictionary<string, string?> input, CancellationToken ct = default)
    {
        me.Require(Permissions.ReportDesign);
        var s = Normalize(sql);
        var t = await ExecuteAsync(s, Args(DetectParams(s, ps), input), ct);
        return t with { Title = "Chạy thử" };
    }

    private async Task<ReportTable> ExecuteAsync(string sql, Dictionary<string, object?> args, CancellationToken ct)
    {
        var t = await runner.RunAsync(sql, args, MaxRows, ct);
        var si = t.Columns.ToList().FindIndex(c => c.Key.Equals(ScopeColumn, StringComparison.OrdinalIgnoreCase));
        var owners = await scope.OwnersAsync(ct);
        IEnumerable<object?[]> rows = t.Rows;
        if (owners is not null)
        {
            if (si < 0) throw new ForbiddenException($"Phạm vi dữ liệu của bạn bị giới hạn, nhưng báo cáo này không có cột {ScopeColumn} để lọc. Nhờ người thiết kế thêm cột này.");
            var set = owners.ToHashSet();
            rows = rows.Where(r => r[si] is Guid g && set.Contains(g));
        }
        // cột người phụ trách chỉ dùng để lọc, không hiển thị
        if (si >= 0)
        {
            var cols = t.Columns.Where((_, i) => i != si).ToList();
            rows = rows.Select(r => r.Where((_, i) => i != si).ToArray());
            return t with { Columns = cols, Rows = rows.ToList() };
        }
        return t with { Rows = rows.ToList() };
    }

    private async Task<CustomReport> LoadAsync(IAppDb db, Guid id, CancellationToken ct)
    {
        if (!me.HasPermission(Permissions.ReportView) && !me.HasPermission(Permissions.ReportDesign)) throw new ForbiddenException();
        var r = await db.Set<CustomReport>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("báo cáo");
        if (!Visible(r, await MyRolesAsync(db, ct), me.HasPermission(Permissions.ReportDesign))) throw new NotFoundException("báo cáo");
        return r;
    }

    private static List<ReportParam> Params(CustomReport r)
    {
        try { return JsonSerializer.Deserialize<List<ReportParam>>(r.ParamsJson, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static string? Describe(List<ReportParam> ps, IReadOnlyDictionary<string, string?> input) =>
        ps.Count == 0 ? null : string.Join(" · ", ps.Select(p => $"{p.Label}: {(input.TryGetValue(p.Name, out var v) && p.Type == "date" && DateOnly.TryParse(v, CultureInfo.InvariantCulture, out var d) ? d.ToString("dd/MM/yyyy") : v)}"));

    private static string? Join(string? a, string? b) => string.IsNullOrEmpty(a) ? b : string.IsNullOrEmpty(b) ? a : $"{a}. {b}";
}
