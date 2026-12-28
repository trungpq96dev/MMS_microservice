
var builder  = WebApplication.CreateBuilder(args).AddMmsService("mms-notification", ownsAudit: false);
var services = builder.Services;

services.AddSingleton(Policies.Permissions);
services.AddReplicatedPermissions();
services.AddReplica<UserChanged>("dbo.UserReplicas");
services.AddReplica<DepartmentChanged>("dbo.DepartmentReplicas");
services.AddReplica<MaterialChanged>("dbo.MaterialReplicas");
services.AddReplica<UnitOfMeasureChanged>("dbo.UnitReplicas");
services.AddReplica<WarehouseChanged>("dbo.WarehouseReplicas");
services.AddReplica<WarehouseBinChanged>("dbo.BinReplicas");
services.AddReplica<SupplierChanged>("dbo.SupplierReplicas");

services.AddOptions<MailOptions>()
    .Bind(builder.Configuration.GetSection(MailOptions.SectionName))
    .Validate(o => !o.Enabled || (!string.IsNullOrWhiteSpace(o.Host) && !string.IsNullOrWhiteSpace(o.FromAddress)),
        "Bật Mail:Enabled thì phải có Mail:Host và Mail:FromAddress.")
    .ValidateOnStart();

services.AddScoped<IEmailNotificationRepository, EmailNotificationRepository>();
services.AddScoped<DirectoryRepository>();
services.AddScoped<EmailNotificationService>();
services.AddScoped<IEmailAttachmentProvider, QrLabelAttachmentProvider>();
services.AddScoped<IEmailSender, SmtpEmailSender>();
services.AddScoped<EmailQueuePump>();
services.AddSingleton<IQrCodeGenerator, QrCodeGenerator>();
services.AddSingleton<IPackageLabelPdfGenerator, PackageLabelPdfGenerator>();
services.AddHostedService<EmailQueueWorker>();

services.AddEventHandler<IssueRequestNotice, NotificationHandlers>();
services.AddEventHandler<PurchaseOrderSent, NotificationHandlers>();
services.AddEventHandler<SupplierEmailRequested, NotificationHandlers>();
services.AddEventHandler<InboundRequestSent, NotificationHandlers>();
services.AddEventHandler<LowStockDetected, NotificationHandlers>();
services.AddEventHandler<BudgetTopUpRequested, NotificationHandlers>();

var app = builder.Build();

await app.InitializeMmsServiceAsync();
app.UseMmsService();
app.Run();
