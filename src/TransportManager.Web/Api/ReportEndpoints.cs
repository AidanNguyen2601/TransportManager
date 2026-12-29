using TransportManager.Modules.Finance;
using TransportManager.SharedKernel;

namespace TransportManager.Web.Api;

/// <summary>Xuất Excel báo cáo (tải bằng trình duyệt, cookie đăng nhập). Mỗi lần xuất ghi nhật ký.</summary>
public static class ReportEndpoints
{
    public static void MapReportEndpoints(this WebApplication app)
    {
        app.MapGet("/export/report/{code}", async (string code, DateOnly from, DateOnly to, StandardReportService svc, ICurrentUser me, IActivityLog log) =>
        {
            me.Require(Permissions.ReportExport);
            var t = await svc.RunAsync(code, from, to);
            await log.LogAsync(AuditActions.Export, "Report", code, new { report = t.Title, from, to, rows = t.Rows.Count });
            return Results.File(Excel.Write(t), Excel.ContentType, Excel.FileName(t.Title, $"{from:yyyyMMdd}-{to:yyyyMMdd}"));
        }).RequireAuthorization();

        // Báo cáo động: tham số lấy từ query (?tu_ngay=2026-01-01&den_ngay=...)
        app.MapGet("/export/custom/{id:guid}", async (Guid id, HttpRequest req, TransportManager.Modules.Core.Application.CustomReportService svc, ICurrentUser me, IActivityLog log) =>
        {
            me.Require(Permissions.ReportExport);
            var input = req.Query.ToDictionary(q => q.Key, q => (string?)q.Value.ToString());
            var t = await svc.RunAsync(id, input);
            await log.LogAsync(AuditActions.Export, "CustomReport", id.ToString(), new { report = t.Title, input, rows = t.Rows.Count });
            return Results.File(Excel.Write(t), Excel.ContentType, Excel.FileName(t.Title, DateTime.UtcNow.AddHours(7).ToString("yyyyMMdd")));
        }).RequireAuthorization();
    }
}
