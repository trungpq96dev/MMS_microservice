
var builder  = WebApplication.CreateBuilder(args).AddMmsService("mms-warehouse");
var services = builder.Services;

services.AddSingleton(Policies.Permissions);
services.AddReplicatedPermissions();
services.AddReplica<UserChanged>("dbo.UserReplicas");
services.AddReplica<DepartmentChanged>("dbo.DepartmentReplicas");
services.AddReplica<MaterialChanged>("dbo.MaterialReplicas");
services.AddReplica<UnitOfMeasureChanged>("dbo.UnitReplicas");
services.AddReplica<WarehouseChanged>("dbo.WarehouseReplicas");
services.AddReplica<WarehouseBinChanged>("dbo.BinReplicas");
services.AddReplica<ShortageReasonChanged>("dbo.ShortageReasonReplicas");
services.AddReplica<SupplierChanged>("dbo.SupplierReplicas");
services.AddReplica<MaterialCategoryChanged>("dbo.CategoryReplicas");

services.AddScoped<IPickOrderRepository, PickOrderRepository>();
services.AddScoped<IPickingRepository, PickingRepository>();
services.AddScoped<IInventoryRepository, InventoryRepository>();
services.AddScoped<IInventoryAlertsRepository, InventoryAlertsRepository>();
services.AddScoped<IPackageRepository, PackageRepository>();
services.AddScoped<IPickingExceptionRepository, PickingExceptionRepository>();
services.AddScoped<IReceivingDiscrepancyRepository, ReceivingDiscrepancyRepository>();
services.AddScoped<IShortageReasonRepository, ShortageReasonRepository>();
services.AddSingleton<IInventoryExcelExporter, ClosedXmlInventoryExcelExporter>();
services.AddSingleton<IQrCodeGenerator, QrCodeGenerator>();

services.AddScoped<FiscalPeriodGuard>();
services.AddScoped<InventoryService>();
services.AddScoped<InventoryAlertsService>();
services.AddScoped<PackageService>();
services.AddScoped<PickOrderAccessPolicy>();
services.AddScoped<LowStockDetector>();
services.AddScoped<PickingSessionGuard>();
services.AddScoped<PickingBoardService>();
services.AddScoped<PickingSessionService>();
services.AddScoped<PickingScanService>();
services.AddScoped<IssueCompletionService>();

services.AddScoped<IReceivingOrderRepository, ReceivingOrderRepository>();
services.AddScoped<IInboundOrderRepository, InboundOrderRepository>();
services.AddScoped<ReceivingService>();
services.AddScoped<InboundReceivingService>();
services.AddScoped<ReceivingDiscrepancyService>();

services.AddEventHandler<IssueRequestApproved, PickOrderHandlers>();
services.AddEventHandler<IssueCancelRequested, PickOrderHandlers>();
services.AddEventHandler<PurchaseOrderSent, ReceivingHandlers>();
services.AddEventHandler<InboundRequestSent, ReceivingHandlers>();
services.AddEventHandler<ReceivingCancelRequested, ReceivingHandlers>();

services.AddScoped<ISapRepository, SapRepository>();
services.AddSingleton<ISapFileParser, SapFileParser>();
services.AddScoped<SapReconciliationService>();
services.AddEventHandler<BudgetTopUpPosted, BudgetTopUpPostedHandler>();

services.AddScoped<IIqcPutAwayRepository, IqcPutAwayRepository>();
services.AddScoped<IVendorReturnRepository, VendorReturnRepository>();
services.AddScoped<IStocktakeRepository, StocktakeRepository>();
services.AddScoped<IqcPutAwayService>();
services.AddScoped<VendorReturnPosting>();
services.AddScoped<VendorReturnService>();
services.AddScoped<StocktakeService>();

services.Configure<PickingOptions>(builder.Configuration.GetSection(PickingOptions.SectionName));
services.AddHostedService<PickingClaimReaper>();

// Nhiều instance thì tín hiệu SignalR phải đi qua Redis mới tới đủ client.
var signalR = services.AddSignalR();
if (builder.Configuration.GetValue<bool>("Redis:Enabled"))
{
    signalR.AddStackExchangeRedis(builder.Configuration["Redis:ConnectionString"]!, o =>
        o.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("mmsms:signalr"));
}
services.AddSingleton<IPickingNotifier, SignalRPickingNotifier>();

var app = builder.Build();

await app.InitializeMmsServiceAsync();
app.UseMmsService();
app.MapHub<PickingHub>(PickingHub.Path);
app.Run();
