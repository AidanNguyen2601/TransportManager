using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Finance;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Tests;

/// <summary>Phân quyền: theo vai trò, theo người dùng (cấp thêm / chặn), theo tính năng và theo phạm vi dữ liệu.</summary>
[Collection("db")]
public class PermissionScopeTests(DbFixture fx)
{
    private async Task<Guid> RoleId(string code) { await using var db = fx.Get<IAppDbFactory>().Create(); return await db.Set<AppRole>().Where(r => r.Code == code).Select(r => r.Id).SingleAsync(); }
    private async Task<Guid?> DeptOf(string user) { await using var db = fx.Get<IAppDbFactory>().Create(); return await db.Set<AppUser>().Where(u => u.UserName == user).Select(u => u.DepartmentId).SingleAsync(); }

    /// <summary>Tạo nhân viên mới (quản trị tạo), trả về id.</summary>
    private async Task<Guid> NewStaffAsync(string userName, string role, Guid? dept, DataScope? scope = null, List<string>? grant = null, List<string>? deny = null)
    {
        await fx.As("admin");
        return await fx.Get<UserAdminService>().SaveAsync(new UserEdit
        {
            UserName = userName, FullName = "Nhân viên " + userName, Password = "Matkhau@1234", DepartmentId = dept, RoleIds = [await RoleId(role)],
            DataScope = scope, GrantedPermissions = grant ?? [], DeniedPermissions = deny ?? []
        });
    }

    [Fact]
    public async Task Quyen_thuc_te_la_vai_tro_cong_cap_them_tru_bi_chan()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var id = await NewStaffAsync("pq-quyen", "KINHDOANH", null, grant: [Permissions.ReportView], deny: [Permissions.OrderCancel]);
        var s = (await fx.Get<AuthService>().GetSessionAsync(id))!;
        Assert.Contains(Permissions.ReportView, s.Permissions);
        Assert.Contains(Permissions.OrderManage, s.Permissions);
        Assert.DoesNotContain(Permissions.OrderCancel, s.Permissions);

        var dir = fx.Get<IDirectory>();
        Assert.Contains(id, await dir.StaffWithPermissionAsync(Permissions.ReportView));
        Assert.DoesNotContain(id, await dir.StaffWithPermissionAsync(Permissions.OrderCancel));

        // bị chặn huỷ đơn: service từ chối dù vẫn tạo / sửa đơn được
        await fx.As("pq-quyen");
        var svc = fx.Get<OrderService>();
        await fx.As("kinhdoanh");
        var order = await svc.SaveAsync(new OrderEdit { CustomerId = await fx.IdAsync<Partner>(p => p.Code == "KH004"), Mode = TransportMode.Ltl, Direction = TradeDirection.Domestic,
            OriginId = await fx.IdAsync<Location>(l => l.Code == "KHO-TD"), DestinationId = await fx.IdAsync<Location>(l => l.Code == "KHO-HN"), CargoDescription = "Hàng test quyền", Packages = 1, GrossKg = 10, Cbm = 0.1m });
        await fx.As("pq-quyen");
        fx.User.Scope = DataScope.All;
        await Assert.ThrowsAsync<ForbiddenException>(() => svc.CancelAsync(order, "thử"));
    }

    [Fact]
    public async Task Doi_quyen_vai_tro_hoac_nguoi_dung_buoc_dang_nhap_lai()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var id = await NewStaffAsync("pq-stamp", "DOIXE", null);
        var auth = fx.Get<AuthService>();
        var s0 = (await auth.GetSessionAsync(id))!.SecurityStamp;

        await fx.As("admin");
        var roles = fx.Get<RoleService>();
        var doixe = (await roles.ListAsync()).Single(r => r.Code == "DOIXE");
        await roles.SaveAsync(doixe with { Permissions = [.. doixe.Permissions, Permissions.ReportView] });
        var s1 = (await auth.GetSessionAsync(id))!;
        Assert.True(s1.SecurityStamp > s0);
        Assert.Contains(Permissions.ReportView, s1.Permissions);
        await roles.SaveAsync(doixe); // trả lại như cũ

        var users = fx.Get<UserAdminService>();
        var m = await users.GetAsync(id);
        var before = (await auth.GetSessionAsync(id))!.SecurityStamp;
        m.DataScope = DataScope.Own;
        await users.SaveAsync(m);
        Assert.True((await auth.GetSessionAsync(id))!.SecurityStamp > before);
        Assert.Equal(DataScope.Own, (await auth.GetSessionAsync(id))!.Scope);

        // không tự bỏ quyền quản lý người dùng của mình
        var self = await users.GetAsync(fx.User.UserId!.Value);
        self.DeniedPermissions = [Permissions.AdminUsers];
        await Assert.ThrowsAsync<ValidationException>(() => users.SaveAsync(self));
    }

    [Fact]
    public async Task Pham_vi_chi_cua_toi_va_phong_ban()
    {
        Assert.SkipUnless(fx.Available, "Không có PostgreSQL");
        var dept = await DeptOf("kinhdoanh");
        // kd khác phòng ban, phạm vi "chỉ của tôi" (theo vai trò KINHDOANH)
        await NewStaffAsync("pq-own", "KINHDOANH", null);
        // trưởng nhóm cùng phòng ban với kinhdoanh, phạm vi phòng ban
        await NewStaffAsync("pq-dept", "KINHDOANH", dept, scope: DataScope.Department);

        await fx.As("kinhdoanh");
        Assert.Equal(DataScope.Own, fx.User.Scope);
        var partners = fx.Get<PartnerService>();
        var orders = fx.Get<OrderService>();
        var mine = await partners.ListAsync(null, true, null, 1, 200);
        Assert.NotEmpty(mine.Items);
        var someOrder = (await orders.ListAsync(null, null, false, null, null, null, false, 1, 1)).Items.Single();

        await fx.As("pq-own");
        Assert.Empty((await partners.ListAsync(null, true, null, 1, 200)).Items);
        Assert.Equal(0, (await orders.ListAsync(null, null, false, null, null, null, false, 1, 20)).Total);
        Assert.Equal(0, (await fx.Get<QuotationService>().ListAsync(null, null, 1, 20)).Total);
        await Assert.ThrowsAsync<NotFoundException>(() => orders.GetAsync(someOrder.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => partners.GetAsync(mine.Items[0].Id));
        // nhà cung cấp không giới hạn phạm vi
        Assert.NotEmpty((await partners.ListAsync(null, false, null, 1, 50)).Items);
        // khách tự tạo: mặc định mình phụ trách nên thấy được
        var newId = await partners.SaveAsync(new Partner { Code = "KHPQ1", Name = "Khách thử phạm vi", IsCustomer = true, CountryCode = "VN", IsActive = true });
        Assert.Single((await partners.ListAsync(null, true, null, 1, 200)).Items, p => p.Id == newId);
        // không sửa được khách ngoài phạm vi
        await fx.As("admin");
        var foreign = await partners.GetAsync(mine.Items[0].Id);
        await fx.As("pq-own");
        await Assert.ThrowsAsync<ForbiddenException>(() => partners.SaveAsync(foreign));

        // cùng phòng ban: thấy khách, đơn của kinhdoanh
        await fx.As("pq-dept");
        Assert.Equal(DataScope.Department, fx.User.Scope);
        var team = (await partners.ListAsync(null, true, null, 1, 200)).Items;
        Assert.All(mine.Items, p => Assert.Contains(team, x => x.Id == p.Id)); // thấy mọi khách của kinhdoanh
        Assert.True(team.Count > mine.Total);                                    // và cả khách của kinhdoanh2 cùng phòng
        Assert.DoesNotContain(team, x => x.Code == "KHPQ1");                       // không thấy khách của người phòng khác
        Assert.Equal(someOrder.Id, (await orders.GetAsync(someOrder.Id)).Order.Id);

        // công nợ phải thu theo khách trong phạm vi
        var st = fx.Get<StatementService>();
        await fx.As("ketoan");
        var all = (await st.ListAsync(StatementKind.Receivable, null, false, null, 1, 200)).Total;
        Assert.True(all > 0);
        fx.User.Scope = DataScope.Own; // kế toán bị giới hạn: không phụ trách khách nào
        Assert.Equal(0, (await st.ListAsync(StatementKind.Receivable, null, false, null, 1, 200)).Total);
        Assert.Empty(await st.AgeingAsync(StatementKind.Receivable));
        Assert.True((await st.ListAsync(StatementKind.Payable, null, false, null, 1, 200)).Total >= 0);
    }
}
