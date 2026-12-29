using TransportManager.Modules.Finance;
using TransportManager.SharedKernel;

namespace TransportManager.Tests;

/// <summary>Báo cáo chuẩn: chạy được, số liệu khớp chéo, tôn trọng quyền và phạm vi dữ liệu.</summary>
[Collection("db")]
public class StandardReportTests(DbFixture fx)
{
    private static readonly DateOnly To = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
    private static readonly DateOnly From = To.AddMonths(-11);

    private static decimal Total(ReportTable t, string key) => (decimal)t.Totals![t.Columns.ToList().FindIndex(c => c.Key == key)]!;

    [Fact]
    public async Task Tat_ca_bao_cao_chuan_chay_duoc_va_khop_cheo()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("admin");
        var svc = fx.Get<StandardReportService>();
        Assert.Equal(StandardReportService.Catalog.Count, svc.Available().Count);
        foreach (var def in StandardReportService.Catalog)
        {
            var t = await svc.RunAsync(def.Code, From, To);
            Assert.Equal(def.Name, t.Title);
            Assert.All(t.Rows, r => Assert.Equal(t.Columns.Count, r.Length));
        }

        var byCustomer = await svc.RunAsync("sales.customer", From, To);
        var byMode = await svc.RunAsync("sales.mode", From, To);
        var byMonth = await svc.RunAsync("sales.month", From, To);
        var byStaff = await svc.RunAsync("sales.staff", From, To);
        Assert.True(Total(byCustomer, "revenue") > 0);
        foreach (var t in new[] { byMode, byMonth, byStaff })
        {
            Assert.Equal(Total(byCustomer, "revenue"), Total(t, "revenue"));
            Assert.Equal(Total(byCustomer, "cost"), Total(t, "cost"));
            Assert.Equal(Total(byCustomer, "orders"), Total(t, "orders"));
        }
        Assert.Equal(12, byMonth.Rows.Count);

        // tuổi nợ khớp báo cáo cũ
        var ar = await svc.RunAsync("fin.ar", From, To);
        var ageing = await fx.Get<StatementService>().AgeingAsync(StatementKind.Receivable);
        Assert.Equal(ageing.Sum(a => a.Total), Total(ar, "total"));
    }

    [Fact]
    public async Task Bao_cao_theo_quyen_va_pham_vi()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var svc = fx.Get<StandardReportService>();

        await fx.As("doixe"); // không có quyền báo cáo
        Assert.Empty(svc.Available());
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.RunAsync("sales.customer", From, To));

        await fx.As("ketoan");
        var all = await svc.RunAsync("sales.customer", From, To);
        Assert.True(all.Rows.Count > 0);
        fx.User.Scope = DataScope.Own; // kế toán bị giới hạn "chỉ của tôi": không phụ trách khách nào
        Assert.Empty((await svc.RunAsync("sales.customer", From, To)).Rows);
        Assert.Empty((await svc.RunAsync("fin.ar", From, To)).Rows);
        // báo cáo đội xe không theo phạm vi kinh doanh
        Assert.Equal((await svc.RunAsync("fleet.vehicle", From, To)).Rows.Count, (await fx.Get<StandardReportService>().RunAsync("fleet.vehicle", From, To)).Rows.Count);

        await Assert.ThrowsAsync<NotFoundException>(() => svc.RunAsync("khong-co", From, To));
        await Assert.ThrowsAsync<ValidationException>(() => svc.RunAsync("sales.customer", From.AddYears(-5), To));
    }
}
