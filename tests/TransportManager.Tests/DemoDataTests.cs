using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Tests;

/// <summary>Dữ liệu mẫu đủ để dùng thử mọi tính năng: file đính kèm, báo cáo động, phạm vi dữ liệu.</summary>
[Collection("db")]
public class DemoDataTests(DbFixture fx)
{
    [Fact]
    public async Task Co_file_dinh_kem_mo_duoc()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await using var db = fx.Get<IAppDbFactory>().Create();
        var files = await db.Set<Attachment>().AsNoTracking().ToListAsync();
        foreach (var t in new[] { EntityTypes.Order, EntityTypes.TripStop, EntityTypes.Expense, EntityTypes.ShipmentDoc, EntityTypes.Vehicle })
            Assert.Contains(files, f => f.OwnerType == t);

        await fx.As("admin");
        var svc = fx.Get<AttachmentService>();
        foreach (var f in new[] { files.First(x => x.ContentType == "application/pdf"), files.First(x => x.ContentType == "image/png") })
        {
            var (meta, stream) = await svc.OpenAsync(f.Id);
            await using var _ = stream;
            var head = new byte[4];
            await stream.ReadExactlyAsync(head);
            Assert.Equal(meta.ContentType == "application/pdf" ? "%PDF"u8.ToArray() : [0x89, (byte)'P', (byte)'N', (byte)'G'], head);
        }
    }

    [Fact]
    public async Task Bao_cao_dong_mau_chay_duoc_va_pham_vi_nhan_vien_kinh_doanh()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("admin");
        var reports = fx.Get<CustomReportService>();
        var list = await reports.ListAsync();
        Assert.True(list.Count(r => r.Group == "Báo cáo động mẫu") >= 3);
        var input = new Dictionary<string, string?> { ["tu_ngay"] = $"{DateTime.UtcNow.Year - 1}-01-01", ["den_ngay"] = $"{DateTime.UtcNow.Year}-12-31" };
        foreach (var r in list.Where(r => r.Group == "Báo cáo động mẫu"))
            Assert.NotNull(await reports.RunAsync(r.Id, input));

        await fx.As("kinhdoanh2");
        var mine = (await fx.Get<PartnerService>().ListAsync(null, true, null, 1, 50)).Items;
        Assert.Contains(mine, p => p.Code == "KH003");
        Assert.DoesNotContain(mine, p => p.Code == "KH001");
        await fx.As("truongkd");
        Assert.Equal(DataScope.Department, fx.User.Scope);
        Assert.Contains(Permissions.ReportView, fx.User.Perms);
    }
}
