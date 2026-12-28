
var builder  = WebApplication.CreateBuilder(args).AddMmsService("mms-reporting", ownsAudit: false);
var services = builder.Services;

services.AddSingleton(Policies.Permissions);
services.AddReplicatedPermissions();
services.AddReplica<UserChanged>("dbo.UserReplicas");
services.AddEventHandler<AuditRecorded, AuditRecordedHandler>();

services.AddScoped<IAuditSearchRepository, AuditSearchRepository>();
services.AddScoped<AuditQueryService>();
services.AddScoped<IDashboardRepository, DashboardComposer>();
services.AddScoped<DashboardService>();

var endpoints = builder.Configuration.GetSection(ServiceEndpoints.SectionName).Get<ServiceEndpoints>() ?? new ServiceEndpoints();

foreach (var (name, address) in new[]
         {
             (nameof(endpoints.Warehouse), endpoints.Warehouse),
             (nameof(endpoints.Requisition), endpoints.Requisition),
             (nameof(endpoints.Notification), endpoints.Notification)
         })
{
    services.AddHttpClient(DashboardComposer.ClientName + name, client =>
    {
        client.BaseAddress = new Uri(address);
        client.Timeout     = TimeSpan.FromSeconds(3);
    });
}

var app = builder.Build();

await app.InitializeMmsServiceAsync();
app.UseMmsService();
app.Run();
