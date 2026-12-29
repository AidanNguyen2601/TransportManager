using TransportManager.Infrastructure;
using TransportManager.Infrastructure.Persistence;
using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace TransportManager.Tests;

/// <summary>Người dùng giả lập, đổi được trong test.</summary>
public sealed class TestUser : ICurrentUser
{
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string? FullName { get; set; }
    public Guid? DepartmentId { get; set; }
    public bool IsAuthenticated => UserId != null;
    public HashSet<string> Perms { get; set; } = [];
    public IReadOnlySet<string> Permissions => Perms;
    public bool HasPermission(string permission) => Perms.Contains(permission);
    public bool IsCustomer { get; set; }
    public bool IsDriver { get; set; }
    public Guid? PartnerId { get; set; }
    public Guid? DriverId { get; set; }
    public DataScope Scope { get; set; }
}

/// <summary>Tạo database PostgreSQL riêng cho mỗi lần chạy test (dữ liệu mẫu đầy đủ), xoá khi xong.</summary>
public sealed class DbFixture : IAsyncLifetime
{
    private readonly string _server = Environment.GetEnvironmentVariable("TRANSPORT_TEST_DB") ?? "Host=localhost;Port=5432;Username=postgres;Password=postgres";
    private string _dbName = "";
    public ServiceProvider Services { get; private set; } = default!;
    public TestUser User { get; } = new();
    public bool Available { get; private set; }

    public async ValueTask InitializeAsync()
    {
        _dbName = $"qlvc_test_{Guid.NewGuid():N}"[..24];
        try
        {
            await using var conn = new NpgsqlConnection(_server + ";Database=postgres;Timeout=3");
            await conn.OpenAsync();
            Available = true;
        }
        catch { return; }

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Main"] = $"{_server};Database={_dbName}",
            ["Storage:RootPath"] = Path.Combine(Path.GetTempPath(), _dbName),
            ["Seed:Demo"] = "true",
        }).Build();
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton<ICurrentUser>(User);
        s.AddTransportManager(config, runJobs: false);
        Services = s.BuildServiceProvider();
        await Services.GetRequiredService<DataSeeder>().RunAsync();
    }

    public T Get<T>() where T : notnull => Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    /// <summary>Đăng nhập giả lập: nhân viên (tên đăng nhập), khách hàng hoặc tài xế (số điện thoại).</summary>
    public async Task<Guid> As(string userName)
    {
        await using var db = Get<IAppDbFactory>().Create();
        var id = await db.Set<AppUser>().Where(u => u.UserName == userName).Select(u => u.Id).SingleAsync();
        var s = (await Get<AuthService>().GetSessionAsync(id))!;
        User.UserId = s.Id; User.UserName = s.UserName; User.FullName = s.FullName; User.DepartmentId = s.DepartmentId; User.Perms = s.Permissions.ToHashSet();
        User.IsCustomer = s.Kind == UserKind.Customer; User.IsDriver = s.Kind == UserKind.Driver; User.PartnerId = s.PartnerId; User.DriverId = s.DriverId; User.Scope = s.Scope;
        return id;
    }

    public async Task<Guid> IdAsync<T>(System.Linq.Expressions.Expression<Func<T, bool>> where) where T : Entity
    {
        await using var db = Get<IAppDbFactory>().Create();
        return await db.Set<T>().Where(where).Select(x => x.Id).FirstAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (!Available) return;
        await Services.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(_server + ";Database=postgres");
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {_dbName} WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition("db")]
public sealed class DbCollection : ICollectionFixture<DbFixture>;
