using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using MMS.BuildingBlocks;
using MMS.Identity;
using MMS.MasterData;
using MMS.Procurement;
using MMS.Requisition;
using MMS.Warehousing;
using Xunit;

namespace MMS.IntegrationTests;

/// <summary>
/// Năm service thật, mỗi service một database riêng, nối nhau qua broker thật.
/// Mặc định dùng Redis Streams; CI đặt MMS_TEST_TRANSPORT=RabbitMq.
/// </summary>
public sealed class ServicesFixture : IAsyncLifetime
{
    private const string Password = "Test@123456";

    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
    private readonly string _server = Environment.GetEnvironmentVariable("MMS_TEST_SQL")
        ?? @"Server=.\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

    public WebApplicationFactory<AuthService> Identity { get; private set; } = null!;
    public WebApplicationFactory<OrganizationService> MasterData { get; private set; } = null!;

    public WebApplicationFactory<BudgetService> Requisition { get; private set; } = null!;
    public WebApplicationFactory<PickingService> Warehouse { get; private set; } = null!;

    public WebApplicationFactory<PurchaseOrderService> Procurement { get; private set; } = null!;
    public string ProcurementDb => $"MMS_Procurement_Test_{_suffix}";

    public string RequisitionDb => $"MMS_Requisition_Test_{_suffix}";
    public string WarehouseDb => $"MMS_Warehouse_Test_{_suffix}";
    public string IdentityDb => $"MMS_Identity_Test_{_suffix}";
    public string MasterDataDb => $"MMS_MasterData_Test_{_suffix}";

    public async Task InitializeAsync()
    {
        Identity = new WebApplicationFactory<AuthService>().WithWebHostBuilder(b =>
        {
            Configure(b, IdentityDb, "mms.identity");
            b.UseSetting("DemoUsers:Enabled", "true");
            b.UseSetting("DemoUsers:DefaultPassword", Password);
        });
        _ = Identity.Server;

        MasterData  = Start<OrganizationService>(MasterDataDb, "mms.masterdata");
        Requisition = Start<BudgetService>(RequisitionDb, "mms.requisition");
        Warehouse   = Start<PickingService>(WarehouseDb, "mms.warehouse");
        Procurement = Start<PurchaseOrderService>(ProcurementDb, "mms.procurement");

        await EventuallyAsync(async () =>
            await ScalarAsync(MasterDataDb, "SELECT COUNT(1) FROM dbo.UserReplicas") == 21
            && await ScalarAsync(MasterDataDb, "SELECT COUNT(1) FROM dbo.RolePermissionReplicas") == 10
            && await ScalarAsync(IdentityDb, "SELECT COUNT(1) FROM dbo.DepartmentReplicas") == 8
            && await ReadyAsync(RequisitionDb) && await ReadyAsync(WarehouseDb) && await ReadyAsync(ProcurementDb)
            && await ScalarAsync(ProcurementDb, "SELECT COUNT(1) FROM dbo.SupplierReplicas") == 15);
    }

    private async Task<bool> ReadyAsync(string database) =>
        await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.UserReplicas") == 21
        && await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.MaterialReplicas") == 30
        && await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.RolePermissionReplicas") == 10
        && await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.DepartmentReplicas") == 8
        && await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.WarehouseReplicas") == 6;

    private WebApplicationFactory<T> Start<T>(string database, string queue) where T : class
    {
        var factory = new WebApplicationFactory<T>().WithWebHostBuilder(b =>
        {
            Configure(b, database, queue);
            b.UseSetting("Jwt:MetadataAddress", "http://localhost/.well-known/openid-configuration");
            b.ConfigureServices(services => services.Configure<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme,
                o => o.BackchannelHttpHandler = Identity.Server.CreateHandler()));
        });
        _ = factory.Server;
        return factory;
    }

    public async Task DisposeAsync()
    {
        await Procurement.DisposeAsync();
        await Warehouse.DisposeAsync();
        await Requisition.DisposeAsync();
        await MasterData.DisposeAsync();

        var redis = await Identity.Services.GetRequiredService<RedisConnectionProvider>().GetDatabaseAsync();
        foreach (var server in redis?.Multiplexer.GetServers() ?? [])
        {
            await foreach (var key in server.KeysAsync(pattern: $"mmsms:test:{_suffix}:*"))
            {
                await redis!.KeyDeleteAsync(key);
            }
        }

        await Identity.DisposeAsync();
        SqlConnection.ClearAllPools();

        await using var connection = new SqlConnection(_server);
        foreach (var db in new[] { IdentityDb, MasterDataDb, RequisitionDb, WarehouseDb, ProcurementDb })
        {
            await connection.ExecuteAsync(
                $"IF DB_ID('{db}') IS NOT NULL BEGIN ALTER DATABASE [{db}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{db}]; END");
        }
    }

    public async Task<(HttpClient Identity, HttpClient MasterData, JsonElement Session)> LoginAsync(string userName)
    {
        var identity = Identity.CreateClient();
        var response = await identity.PostAsJsonAsync("/api/auth/login", new { userName, password = Password });
        response.EnsureSuccessStatusCode();

        var session    = await response.Content.ReadFromJsonAsync<JsonElement>();
        var masterData = MasterData.CreateClient();
        var header     = new AuthenticationHeaderValue("Bearer", session.GetProperty("accessToken").GetString());

        identity.DefaultRequestHeaders.Authorization   = header;
        masterData.DefaultRequestHeaders.Authorization = header;
        return (identity, masterData, session);
    }

    public async Task<HttpClient> ClientAsync<T>(WebApplicationFactory<T> service, string userName) where T : class
    {
        var (identity, _, _) = await LoginAsync(userName);
        var client = service.CreateClient();
        client.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        return client;
    }

    public async Task<decimal> DecimalAsync(string database, string sql, object? args = null)
    {
        await using var connection = new SqlConnection(_server + ";Database=" + database);
        return await connection.ExecuteScalarAsync<decimal>(sql, args);
    }

    public async Task<int> ScalarAsync(string database, string sql, object? args = null)
    {
        await using var connection = new SqlConnection(_server + ";Database=" + database);
        return await connection.ExecuteScalarAsync<int>(sql, args);
    }

    public static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(40);

        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Quá 40 giây mà dữ liệu giữa hai service chưa khớp.");
            await Task.Delay(100);
        }
    }

    private void Configure(IWebHostBuilder builder, string database, string queue)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Database:ConnectionString", _server + ";Database=" + database);
        builder.UseSetting("Redis:KeyPrefix", $"mmsms:test:{_suffix}:{queue}:");
        builder.UseSetting("Messaging:Transport", Environment.GetEnvironmentVariable("MMS_TEST_TRANSPORT") ?? "RedisStreams");
        builder.UseSetting("Messaging:StreamPrefix", $"mmsms:test:{_suffix}:");
        builder.UseSetting("Messaging:RedeliverAfterMilliseconds", "500");
        builder.UseSetting("Messaging:RabbitUserName", Environment.GetEnvironmentVariable("MMS_TEST_RABBIT_USER") ?? "guest");
        builder.UseSetting("Messaging:RabbitPassword", Environment.GetEnvironmentVariable("MMS_TEST_RABBIT_PASSWORD") ?? "guest");
    }
}

/// <summary>Các lớp test dùng chung một bộ service: broker chỉ có một bộ queue.</summary>
[CollectionDefinition("services")]
public sealed class ServicesCollection : ICollectionFixture<ServicesFixture>;
