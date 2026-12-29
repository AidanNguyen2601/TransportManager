using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Tests;

/// <summary>Báo cáo động bằng SQL: chạy đúng, chặn ghi / đọc bảng nhạy cảm, đúng quyền và phạm vi.</summary>
[Collection("db")]
public class CustomReportTests(DbFixture fx)
{
    private static readonly Dictionary<string, string?> Year = new() { ["tu_ngay"] = $"{DateTime.UtcNow.Year}-01-01", ["den_ngay"] = $"{DateTime.UtcNow.Year}-12-31" };

    private async Task<Guid> RoleId(string code) { await using var db = fx.Get<IAppDbFactory>().Create(); return await db.Set<AppRole>().Where(r => r.Code == code).Select(r => r.Id).SingleAsync(); }

    [Fact]
    public async Task Thiet_ke_va_chay_bao_cao_co_tham_so()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("admin");
        var svc = fx.Get<CustomReportService>();
        var ds = await svc.DatasetsAsync();
        Assert.Contains(ds, d => d.Name == "report.don_hang" && d.Columns.Any(c => c.Column == "khach_hang"));
        Assert.DoesNotContain(ds, d => d.Columns.Any(c => c.Column.Contains("password")));

        var id = await svc.SaveAsync(new CustomReportEdit
        {
            Name = "Doanh thu theo khách (test)",
            Sql = """
                  SELECT d.doi_tac AS khach_hang, count(DISTINCT d.so_don) AS so_don, sum(d.so_tien_vnd) AS doanh_thu, d.sales_user_id
                  FROM report.doanh_thu_chi_phi d
                  WHERE d.loai = 'Doanh thu' AND d.ngay BETWEEN @tu_ngay AND @den_ngay  -- @khong_phai_tham_so trong chú thích
                  GROUP BY d.doi_tac, d.sales_user_id ORDER BY doanh_thu DESC;
                  """
        });
        var edit = await svc.GetAsync(id);
        Assert.Equal(["tu_ngay", "den_ngay"], edit.Params.Select(p => p.Name));
        Assert.All(edit.Params, p => Assert.Equal("date", p.Type));

        var t = await svc.RunAsync(id, Year);
        Assert.True(t.Rows.Count > 0);
        Assert.Equal(["khach_hang", "so_don", "doanh_thu"], t.Columns.Select(c => c.Key)); // sales_user_id tự ẩn
        Assert.Equal(ColumnKind.Money, t.Columns[2].Kind);
        await Assert.ThrowsAsync<ValidationException>(() => svc.RunAsync(id, new Dictionary<string, string?> { ["tu_ngay"] = "abc", ["den_ngay"] = "2026-01-01" }));

        // phạm vi "chỉ của tôi" (kế toán không phụ trách khách nào): không còn dòng nào
        await fx.As("ketoan");
        fx.User.Scope = DataScope.Own;
        Assert.Empty((await svc.RunAsync(id, Year)).Rows);
        // nhân viên kinh doanh không có quyền xem báo cáo
        await fx.As("kinhdoanh");
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.RunAsync(id, Year));

        // vai trò được xem: chỉ kế toán
        await fx.As("admin");
        edit.ViewRoleIds = [await RoleId("KETOAN")];
        await svc.SaveAsync(edit);
        await fx.As("giamdoc"); // có quyền xem báo cáo nhưng không thuộc vai trò kế toán
        Assert.DoesNotContain(await svc.ListAsync(), r => r.Id == id);
        await Assert.ThrowsAsync<NotFoundException>(() => svc.RunAsync(id, Year));
        await fx.As("ketoan");
        Assert.Contains(await svc.ListAsync(), r => r.Id == id);
        Assert.Equal(t.Rows.Count, (await svc.RunAsync(id, Year)).Rows.Count);
        // người xem không thấy câu lệnh, không sửa được
        Assert.Equal("", (await svc.GetAsync(id)).Sql);
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.SaveAsync(edit));
    }

    [Theory]
    [InlineData("UPDATE sales.orders SET note = 'x'")]
    [InlineData("DELETE FROM sales.orders")]
    [InlineData("SELECT 1; DROP TABLE sales.orders")]
    [InlineData("")]
    public async Task Tu_choi_cau_lenh_khong_phai_select(string sql)
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("admin");
        await Assert.ThrowsAsync<ValidationException>(() => fx.Get<CustomReportService>().PreviewAsync(sql, [], new Dictionary<string, string?>()));
    }

    [Theory]
    [InlineData("SELECT user_name, password_hash FROM core.users")]
    [InlineData("SELECT * FROM sales.orders")]
    [InlineData("SELECT pg_read_file('/etc/passwd')")]
    [InlineData("WITH x AS (DELETE FROM sales.orders RETURNING id) SELECT count(*) FROM x")]
    [InlineData("SELECT * FROM report.khong_co_view")]
    public async Task Chan_doc_ngoai_schema_report_va_chan_ghi(string sql)
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("admin");
        await Assert.ThrowsAsync<AppException>(() => fx.Get<CustomReportService>().PreviewAsync(sql, [], new Dictionary<string, string?>()));
        await using var db = fx.Get<IAppDbFactory>().Create();
        Assert.True(await db.Set<TransportManager.Modules.Sales.TransportOrder>().AnyAsync());
    }

    [Fact]
    public async Task Pham_vi_gioi_han_can_cot_nguoi_phu_trach()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("admin");
        var svc = fx.Get<CustomReportService>();
        var id = await svc.SaveAsync(new CustomReportEdit { Name = "Xe (test)", Sql = "SELECT bien_so, loai_xe, so_km FROM report.xe ORDER BY bien_so" });
        Assert.True((await svc.RunAsync(id, new Dictionary<string, string?>())).Rows.Count > 0);
        await fx.As("kinhdoanh"); // phạm vi "chỉ của tôi", báo cáo không có cột sales_user_id
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.RunAsync(id, new Dictionary<string, string?>()));
        await fx.As("doixe"); // không có quyền xem báo cáo
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.RunAsync(id, new Dictionary<string, string?>()));
    }
}
