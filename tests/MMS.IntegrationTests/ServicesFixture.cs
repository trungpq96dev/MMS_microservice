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
using MMS.Identity.Features.Auth;
using MMS.MasterData.Features.Materials;
using MMS.Notification.Features.Emails;
using MMS.Procurement.Features.PurchaseOrders;
using MMS.Reporting.Features.Dashboard;
using MMS.Requisition.Features.Budgets;
using MMS.Warehouse.Features.Inventory;
using Xunit;

namespace MMS.IntegrationTests;

/// <summary>
/// Bảy service thật, mỗi service một database riêng, nối nhau qua broker thật.
/// Mặc định dùng Redis Streams; CI đặt MMS_TEST_TRANSPORT=RabbitMq.
/// </summary>
public sealed class ServicesFixture : IAsyncLifetime
{
    private const string Password = "Test@123456";

    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
    private readonly string _server = Environment.GetEnvironmentVariable("MMS_TEST_SQL")
        ?? @"Server=.\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

    public WebApplicationFactory<AuthService> Identity { get; private set; } = null!;
    public WebApplicationFactory<MaterialService> MasterData { get; private set; } = null!;

    public WebApplicationFactory<BudgetService> Requisition { get; private set; } = null!;
    public WebApplicationFactory<InventoryService> Warehouse { get; private set; } = null!;

    public WebApplicationFactory<PurchaseOrderService> Procurement { get; private set; } = null!;
    public string ProcurementDb => $"MMS_Procurement_Test_{_suffix}";

    public WebApplicationFactory<EmailNotificationService> Notification { get; private set; } = null!;
    public WebApplicationFactory<DashboardService> Reporting { get; private set; } = null!;
    public FakeMailbox Mailbox { get; } = new();
    public string NotificationDb => $"MMS_Notification_Test_{_suffix}";
    public string ReportingDb => $"MMS_Reporting_Test_{_suffix}";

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

        MasterData  = Start<MaterialService>(MasterDataDb, "mms.masterdata");
        Requisition = Start<BudgetService>(RequisitionDb, "mms.requisition");
        Warehouse   = Start<InventoryService>(WarehouseDb, "mms.warehouse");
        Procurement = Start<PurchaseOrderService>(ProcurementDb, "mms.procurement");
        Notification = Start<EmailNotificationService>(NotificationDb, "mms.notification", b =>
        {
            b.UseSetting("Mail:PumpIntervalSeconds", "1");
            b.UseSetting("Mail:RetryBaseSeconds", "1");
            b.ConfigureServices(s => s.AddSingleton<IEmailSender>(Mailbox));
        });
        Reporting = Start<DashboardService>(ReportingDb, "mms.reporting", b => b.ConfigureServices(s =>
        {
            s.AddHttpClient("dashboardWarehouse").ConfigurePrimaryHttpMessageHandler(() => Warehouse.Server.CreateHandler());
            s.AddHttpClient("dashboardRequisition").ConfigurePrimaryHttpMessageHandler(() => Requisition.Server.CreateHandler());
            // Notification cố ý trỏ vào nơi không có ai nghe, để thử dashboard thiếu một service.
            s.AddHttpClient("dashboardNotification").ConfigurePrimaryHttpMessageHandler(() => new DeadHandler());
        }));

        await EventuallyAsync(async () =>
            await ScalarAsync(MasterDataDb, "SELECT COUNT(1) FROM dbo.UserReplicas") == 21
            && await ScalarAsync(MasterDataDb, "SELECT COUNT(1) FROM dbo.RolePermissionReplicas") == 10
            && await ScalarAsync(IdentityDb, "SELECT COUNT(1) FROM dbo.DepartmentReplicas") == 8
            && await ReadyAsync(RequisitionDb) && await ReadyAsync(WarehouseDb) && await ReadyAsync(ProcurementDb)
            && await ScalarAsync(ProcurementDb, "SELECT COUNT(1) FROM dbo.SupplierReplicas") == 15
            && await ReadyAsync(NotificationDb)
            // Chưa có bản sao quyền thì mọi request vào Reporting đều bị 403.
            && await ScalarAsync(ReportingDb, "SELECT COUNT(1) FROM dbo.RolePermissionReplicas") == 10);

        // Dữ liệu mẫu chỉ có FY2026. Sang năm khác thì mở kỳ như kế toán vẫn làm.
        await BudgetPeriodAsync(DateTime.UtcNow.Year);
    }

    /// <summary>Id kỳ ngân sách của một năm; chưa có thì mở qua API với mức cấp như năm 2026.</summary>
    public async Task<int> BudgetPeriodAsync(int year)
    {
        const string find = "SELECT ISNULL(MAX(Id), 0) FROM dbo.BudgetPeriods WHERE Code = @code";
        var code = $"FY{year}";

        if (await ScalarAsync(RequisitionDb, find, new { code }) == 0)
        {
            var accounting = await ClientAsync(Requisition, "accounting");
            var response   = await accounting.PostAsJsonAsync("/api/budgets/periods", new
            {
                year,
                allocations = new[]
                {
                    new { departmentId = 1, amount = 100_000_000 }, new { departmentId = 2, amount = 80_000_000 },
                    new { departmentId = 3, amount = 120_000_000 }, new { departmentId = 4, amount = 50_000_000 }
                }
            });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        return await ScalarAsync(RequisitionDb, find, new { code });
    }

    /// <summary>Requisition thứ hai trên cùng database, nhưng đồng hồ đứng ở thời điểm cho trước.</summary>
    public WebApplicationFactory<BudgetService> RequisitionAt(DateTime utcNow) =>
        Requisition.WithWebHostBuilder(b => b.ConfigureServices(
            s => s.AddSingleton<IDateTimeProvider>(new FixedClock(utcNow))));

    private sealed class FixedClock(DateTime utcNow) : IDateTimeProvider
    {
        public DateTime UtcNow => utcNow;
    }

    private async Task<bool> ReadyAsync(string database) =>
        await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.UserReplicas") == 21
        && await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.MaterialReplicas") == 30
        && await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.RolePermissionReplicas") == 10
        && await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.DepartmentReplicas") == 8
        && await ScalarAsync(database, "SELECT COUNT(1) FROM dbo.WarehouseReplicas") == 6;

    private WebApplicationFactory<T> Start<T>(
        string database, string queue, Action<IWebHostBuilder>? extra = null) where T : class
    {
        var factory = new WebApplicationFactory<T>().WithWebHostBuilder(b =>
        {
            Configure(b, database, queue);
            b.UseSetting("Jwt:MetadataAddress", "http://localhost/.well-known/openid-configuration");
            b.ConfigureServices(services => services.Configure<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme,
                o => o.BackchannelHttpHandler = Identity.Server.CreateHandler()));
            extra?.Invoke(b);
        });
        _ = factory.Server;
        return factory;
    }

    public async Task DisposeAsync()
    {
        await Reporting.DisposeAsync();
        await Notification.DisposeAsync();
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
        foreach (var db in new[] { IdentityDb, MasterDataDb, RequisitionDb, WarehouseDb, ProcurementDb, NotificationDb, ReportingDb })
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

    public static async Task EventuallyAsync(Func<Task<bool>> condition, Func<Task<string>>? describe = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(40);

        while (!await condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                Assert.Fail("Quá 40 giây mà dữ liệu giữa hai service chưa khớp. " + (describe is null ? "" : await describe()));
            }

            await Task.Delay(100);
        }
    }

    /// <summary>Trạng thái hàng đợi thư, để biết nghẽn ở đâu khi test hỏng trên CI.</summary>
    public async Task<string> MailStateAsync(int entityId)
    {
        await using var connection = new SqlConnection(_server + ";Database=" + NotificationDb);
        var rows = await connection.QueryAsync<string>(
            """
            SELECT CONCAT(EventType, '/', Status, '/', AttemptCount, '/next ', NextAttemptAt, '/', LEFT(LastError, 80))
            FROM dbo.EmailNotifications WHERE EntityId = @entityId
            UNION ALL
            SELECT CONCAT('all ', Status, '=', COUNT(1)) FROM dbo.EmailNotifications GROUP BY Status
            """, new { entityId });
        var redis = await Notification.Services.GetRequiredService<RedisConnectionProvider>().GetDatabaseAsync();
        var ttl   = redis is null ? null : await redis.KeyTimeToLiveAsync($"mmsms:test:{_suffix}:mms.notification:lock:email-pump");
        return $"now {DateTime.UtcNow:HH:mm:ss}, lock ttl {ttl}, {string.Join("; ", rows)}";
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

/// <summary>Thay SMTP: ghi lại thư đã gửi, và cho phép giả lập máy chủ thư hỏng.</summary>
public sealed class FakeMailbox : IEmailSender
{
    private int _failures;

    public System.Collections.Concurrent.ConcurrentBag<EmailNotification> Sent { get; } = [];
    public bool IsEnabled => true;

    public void FailNext(int times) => _failures = times;

    public Task SendAsync(EmailNotification notification, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Decrement(ref _failures) >= 0)
        {
            throw new InvalidOperationException("SMTP hỏng");
        }

        Sent.Add(notification);
        return Task.CompletedTask;
    }
}

public sealed class DeadHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        throw new HttpRequestException("Connection refused");
}
