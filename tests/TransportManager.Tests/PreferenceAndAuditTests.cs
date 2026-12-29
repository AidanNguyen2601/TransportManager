using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Tests;

/// <summary>Cấu hình người dùng (giao diện, lưới) và nhật ký thao tác.</summary>
[Collection("db")]
public class PreferenceAndAuditTests(DbFixture fx)
{
    [Fact]
    public async Task Cau_hinh_rieng_tung_nguoi_va_xoa_ve_mac_dinh()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var prefs = fx.Get<PreferenceService>();

        await fx.As("kinhdoanh");
        await prefs.SetAsync("grid.test", """{"pageSize":50}""");
        await prefs.SetAsync("grid.test", """{"pageSize":100}""");
        Assert.Equal(100, System.Text.Json.JsonDocument.Parse((await prefs.GetAsync("grid.test"))!).RootElement.GetProperty("pageSize").GetInt32());

        await fx.As("ketoan");
        Assert.Null(await prefs.GetAsync("grid.test"));

        await fx.As("kinhdoanh");
        await prefs.SetAsync("grid.test", null);
        Assert.Null(await prefs.GetAsync("grid.test"));

        await Assert.ThrowsAsync<ValidationException>(() => prefs.SetAsync("grid.test", "không phải json"));
        await Assert.ThrowsAsync<ValidationException>(() => prefs.SetAsync("", "{}"));
    }

    [Fact]
    public async Task Mac_dinh_cong_ty_can_quyen_thiet_lap()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var prefs = fx.Get<PreferenceService>();

        await fx.As("kinhdoanh");
        await Assert.ThrowsAsync<ForbiddenException>(() => prefs.SetCompanyAsync("ui.test", """{"mode":"dark"}"""));

        await fx.As("admin");
        await prefs.SetCompanyAsync("ui.test", """{"mode":"dark"}""");
        await fx.As("kinhdoanh");
        Assert.Contains("dark", await prefs.GetCompanyAsync("ui.test"));

        await fx.As("admin");
        await prefs.SetCompanyAsync("ui.test", null);
        Assert.Null(await prefs.GetCompanyAsync("ui.test"));
    }

    [Fact]
    public async Task Ghi_nhat_ky_dang_nhap_sai_khoa_va_dang_nhap_dung()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var auth = fx.Get<AuthService>();
        await using var db = fx.Get<IAppDbFactory>().Create();
        var uid = await db.Set<AppUser>().Where(u => u.UserName == "chungtu").Select(u => u.Id).SingleAsync();
        var since = DateTime.UtcNow.AddSeconds(-1);

        Assert.Equal("chungtu", (await auth.LoginAsync("chungtu", "Demo@2026", webOnlyStaff: true)).UserName);
        await Assert.ThrowsAsync<AppException>(() => auth.LoginAsync("khong-co-ai", "x", webOnlyStaff: true));
        for (var i = 0; i < AuthService.MaxFailedLogins; i++)
            await Assert.ThrowsAsync<AppException>(() => auth.LoginAsync("chungtu", "sai-mat-khau", webOnlyStaff: true));
        // đang khoá: mật khẩu đúng vẫn bị từ chối và ghi nhật ký
        await Assert.ThrowsAsync<AppException>(() => auth.LoginAsync("chungtu", "Demo@2026", webOnlyStaff: true));

        var log = await db.Set<AuditEntry>().AsNoTracking().Where(a => a.At >= since && a.EntityType == AuthService.SessionEntity).ToListAsync();
        Assert.Single(log, a => a.Action == AuditActions.Login && a.UserId == uid);
        Assert.Single(log, a => a.Action == AuditActions.Locked && a.UserId == uid);
        Assert.Equal(AuthService.MaxFailedLogins + 1, log.Count(a => a.Action == AuditActions.LoginFailed && a.UserId == uid));
        Assert.Single(log, a => a.Action == AuditActions.LoginFailed && a.UserId == null && a.UserName == "khong-co-ai");
        Assert.DoesNotContain(log, a => a.Changes != null && a.Changes.Contains("sai-mat-khau"));
        // đăng nhập không sinh thêm dòng "Sửa người dùng" chỉ vì giờ đăng nhập / số lần sai
        var userRows = await db.Set<AuditEntry>().AsNoTracking().Where(a => a.At >= since && a.EntityType == nameof(AppUser) && a.EntityId == uid.ToString()).ToListAsync();
        Assert.DoesNotContain(userRows, a => a.Changes != null && (a.Changes.Contains("LastLoginAt") || a.Changes.Contains("FailedLoginCount")));

        // mở khoá để không ảnh hưởng test khác
        var u = await db.Set<AppUser>().SingleAsync(x => x.Id == uid);
        u.LockedUntil = null; u.FailedLoginCount = 0;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Loc_nhat_ky_theo_thao_tac_va_can_quyen()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        await fx.As("doixe");
        await fx.Get<IActivityLog>().LogAsync(AuditActions.Download, "Attachment", "test-file", new { file = "a.pdf" });

        var q = fx.Get<AuditQueryService>();
        await Assert.ThrowsAsync<ForbiddenException>(() => q.ListAsync(null, null, null, null, null, 1));

        await fx.As("admin");
        var r = await q.ListAsync(null, AuditActions.Download, "doixe", null, null, 1, 100);
        Assert.Contains(r.Items, a => a.EntityId == "test-file" && a.Changes!.Contains("a.pdf"));
        Assert.All(r.Items, a => Assert.Equal(AuditActions.Download, a.Action));
    }
}
