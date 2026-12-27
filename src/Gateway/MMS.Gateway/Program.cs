using System.Threading.RateLimiting;
using MMS.BuildingBlocks;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables("MMS_");
builder.Host.UseSerilog((context, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.WithProperty("Service", "mms-gateway"));
builder.AddMmsTelemetry("mms-gateway");

builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// Chặn dò mật khẩu ngay ở cửa. Tính theo IP, chỉ áp cho route login.
var loginPerMinute = builder.Configuration.GetValue("RateLimit:LoginPerMinute", 20);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseForwardedHeaders(MmsServiceExtensions.TrustedProxies(app.Configuration));
app.UseSerilogRequestLogging();
app.UseRateLimiter();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapReverseProxy();

// Phần chưa tách sang service: trả lỗi rõ ràng thay vì 404 mơ hồ.
app.Map("/api/{**path}", NotMigrated);
app.Map("/api/purchase-orders/{id}/resend-email", NotMigrated); // email thuộc Notification, Phase 4

app.Run();

static IResult NotMigrated(HttpContext context) => Results.Problem(
    title: "Not migrated",
    detail: "This feature has not been moved to the microservice version yet.",
    statusCode: StatusCodes.Status501NotImplemented,
    instance: context.Request.Path,
    extensions: new Dictionary<string, object?> { ["code"] = "NOT_MIGRATED" });
