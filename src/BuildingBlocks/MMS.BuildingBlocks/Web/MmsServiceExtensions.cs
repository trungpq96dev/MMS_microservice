using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MMS.Contracts;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

namespace MMS.BuildingBlocks;

public sealed class JwtValidationOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "MMS.Identity";
    public string Audience { get; set; } = "MMS.Client";
    public int ClockSkewSeconds { get; set; } = 30;

    /// <summary>Tài liệu OIDC của Identity; khóa công khai lấy từ jwks_uri trong đó.</summary>
    public string? MetadataAddress { get; set; }
}

/// <summary>Phần khung giống nhau của mọi service nghiệp vụ.</summary>
public static class MmsServiceExtensions
{
    [MethodImpl(MethodImplOptions.NoInlining)] // GetCallingAssembly phải thấy đúng service gọi
    public static WebApplicationBuilder AddMmsService(
        this WebApplicationBuilder builder, string serviceName, bool ownsAudit = true)
    {
        var assembly = Assembly.GetCallingAssembly();
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        // Secret truyền bằng biến môi trường MMS_*, ví dụ MMS_Database__ConnectionString.
        builder.Configuration.AddEnvironmentVariables("MMS_");

        var services      = builder.Services;
        var configuration = builder.Configuration;

        builder.Host.UseSerilog((context, sp, logger) => logger
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(sp)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", serviceName));

        builder.AddMmsTelemetry(serviceName);

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "Thiếu Database:ConnectionString.")
            .ValidateOnStart();

        // Mỗi service một thư mục con, để hai service nằm chung thư mục (như trong test) không đè script của nhau.
        services.PostConfigure<DatabaseOptions>(o => o.ScriptsPath = string.IsNullOrWhiteSpace(o.ScriptsPath)
            ? Path.Combine(AppContext.BaseDirectory, "database", assembly.GetName().Name!)
            : o.ScriptsPath);
        services.AddSingleton<DatabaseInitializer>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton(new ServiceInfo(serviceName));

        if (ownsAudit)
        {
            services.AddScoped<IAuditLogRepository, AuditLogRepository>();
            services.AddScoped<IAuditService, AuditService>();
            services.AddScoped<ISnapshotSource, AuditSnapshot>();
        }

        services.AddHttpContextAccessor();
        services.AddScoped<MessageActor>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();

        AddRedis(services, configuration);
        AddMessaging(services, configuration);
        AddSecurity(services, configuration);

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Singleton);
        services.AddProblemDetails();
        services
            .AddControllers(options =>
            {
                options.Filters.Add<ValidationFilter>();
                options.SuppressAsyncSuffixInActionNames = false;
            })
            .AddJsonOptions(options =>
            {
                var json = options.JsonSerializerOptions;
                json.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
                json.Converters.Add(new JsonStringEnumConverter());
                json.Converters.Add(new UtcDateTimeConverter());
                json.Converters.Add(new NullableUtcDateTimeConverter());
            });

        return builder;
    }

    public static WebApplicationBuilder AddMmsTelemetry(this WebApplicationBuilder builder, string serviceName)
    {
        // Không có OTEL_EXPORTER_OTLP_ENDPOINT thì vẫn sinh traceId, chỉ không gửi đi đâu.
        var export = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(MessagingDiagnostics.Source.Name)
                    .AddAspNetCoreInstrumentation(o =>
                        o.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                    .AddHttpClientInstrumentation();

                if (export)
                {
                    tracing.AddOtlpExporter();
                }
            });

        return builder;
    }

    /// <summary>Đăng ký handler; routing key phải có trong EventTopology của queue này.</summary>
    public static IServiceCollection AddEventHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : IIntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        services.AddScoped<IIntegrationEventHandler<TEvent>, THandler>();
        services.AddSingleton(EventSubscription.For<TEvent>());
        return services;
    }

    /// <summary>Dùng cho mọi service trừ Identity: kiểm quyền trên bản sao đồng bộ bằng event.</summary>
    public static IServiceCollection AddReplicatedPermissions(this IServiceCollection services)
    {
        services.AddSingleton<ReplicaPermissionCache>();
        services.AddScoped<IPermissionChecker, ReplicaPermissionChecker>();
        return services.AddEventHandler<RolePermissionsChanged, RolePermissionsReplicaHandler>();
    }

    /// <summary>Dựng schema và xếp snapshot. Chạy trước khi nhận request.</summary>
    public static async Task InitializeMmsServiceAsync(this WebApplication app)
    {
        if (app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.RunMigrationsOnStartup)
        {
            await app.Services.GetRequiredService<DatabaseInitializer>().RunAsync();
        }

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SnapshotPublisher>().RunAsync();
    }

    public static WebApplication UseMmsService(this WebApplication app)
    {
        app.UseForwardedHeaders(TrustedProxies(app.Configuration));
        app.UseSerilogRequestLogging(); // nằm ngoài để ghi đúng mã lỗi trả về client
        app.UseMiddleware<ExceptionMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<RequestContextMiddleware>();
        app.MapControllers();
        app.MapHealth();
        return app;
    }

    /// <summary>Audit cần IP thật của client; chỉ tin X-Forwarded-For từ mạng nội bộ.</summary>
    public static ForwardedHeadersOptions TrustedProxies(IConfiguration configuration)
    {
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit     = 1
        };
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        foreach (var network in configuration.GetSection("TrustedProxies:Networks").Get<string[]>()
                                ?? ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.0/8", "::1/128"])
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }

        return options;
    }

    private static void MapHealth(this WebApplication app)
    {
        app.MapGet("/health/live", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

        // Broker hỏng không làm service ngừng nhận request: event nằm chờ ở Outbox.
        // Chỉ mất database mới tính là không phục vụ được.
        app.MapGet("/health", async (
            IUnitOfWork uow, IMessageTransport transport, RedisConnectionProvider redis, CancellationToken ct) =>
        {
            var sql = true;
            try { await uow.ExecuteScalarAsync<int>("SELECT 1;", null, ct); }
            catch { sql = false; }

            var broker      = await transport.IsHealthyAsync(ct);
            var redisStatus = await redis.CheckHealthAsync(ct);

            var body = new
            {
                status    = !sql ? "unhealthy" : broker && redisStatus != "unhealthy" ? "ok" : "degraded",
                sql       = sql ? "ok" : "unhealthy",
                messaging = broker ? "ok" : "unhealthy",
                redis     = redisStatus
            };

            return Results.Json(body, statusCode: sql ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
        }).AllowAnonymous();
    }

    private static void AddRedis(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RedisOptions>(configuration.GetSection(RedisOptions.SectionName));
        services.AddSingleton<RedisConnectionProvider>();

        if (configuration.GetValue<bool>($"{RedisOptions.SectionName}:Enabled"))
        {
            services.AddSingleton<ICacheService, RedisCacheService>();
            services.AddSingleton<ITokenBlacklistService, RedisTokenBlacklistService>();
            services.AddSingleton<IDistributedLock, RedisDistributedLock>();
        }
        else
        {
            services.AddSingleton<ICacheService, InMemoryCacheService>();
            services.AddSingleton<ITokenBlacklistService, InMemoryTokenBlacklistService>();
            services.AddSingleton<IDistributedLock, NoOpDistributedLock>();
        }
    }

    private static void AddMessaging(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(MessagingOptions.SectionName);
        services.Configure<MessagingOptions>(section);

        if (section.GetValue(nameof(MessagingOptions.Transport), MessageTransport.RabbitMq) == MessageTransport.RabbitMq)
        {
            services.AddSingleton<IMessageTransport, RabbitMqTransport>();
        }
        else
        {
            services.AddSingleton<IMessageTransport, RedisStreamsTransport>();
        }

        services.AddScoped<IOutbox, Outbox>();
        services.AddScoped<SnapshotPublisher>();
        services.AddSingleton<InboxDispatcher>();
        services.AddHostedService<OutboxPublisherWorker>();
        services.AddHostedService<ConsumerWorker>();
    }

    private static void AddSecurity(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtValidationOptions>(configuration.GetSection(JwtValidationOptions.SectionName));
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtValidationOptions>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;

                if (!string.IsNullOrWhiteSpace(jwt.MetadataAddress))
                {
                    options.MetadataAddress      = jwt.MetadataAddress;
                    options.RequireHttpsMetadata = false; // gọi trong mạng nội bộ
                }

                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer           = true,
                    ValidIssuer              = jwt.Issuer,
                    ValidateAudience         = true,
                    ValidAudience            = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime         = true,
                    ValidAlgorithms          = [SecurityAlgorithms.RsaSha256],
                    ClockSkew                = TimeSpan.FromSeconds(jwt.ClockSkewSeconds),
                    RoleClaimType            = ClaimTypes.Role,
                    NameClaimType            = ClaimTypes.Name
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var token = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && context.Request.Path.StartsWithSegments("/hubs"))
                        {
                            context.Token = token;
                        }
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var jti = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Jti);
                        var blacklist = context.HttpContext.RequestServices.GetRequiredService<ITokenBlacklistService>();

                        if (!string.IsNullOrWhiteSpace(jti)
                            && await blacklist.IsRevokedAsync(jti, context.HttpContext.RequestAborted))
                        {
                            context.Fail("Token has been revoked.");
                        }
                    }
                };
            });

        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, DynamicPermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, DynamicPermissionAuthorizationHandler>();
    }
}
