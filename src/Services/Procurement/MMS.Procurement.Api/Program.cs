
var builder  = WebApplication.CreateBuilder(args).AddMmsService("mms-procurement");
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

services.AddScoped<IUserRepository, UserRepository>();
services.AddScoped<IDepartmentRepository, DepartmentRepository>();
services.AddScoped<IMaterialRepository, MaterialRepository>();
services.AddScoped<IWarehouseRepository, WarehouseRepository>();
services.AddScoped<ISupplierRepository, SupplierRepository>();
services.AddScoped<IPurchaseOrderRepository, PurchaseOrderRepository>();
services.AddScoped<IInboundRequestRepository, InboundRequestRepository>();
services.AddScoped<IPurchaseRequestRepository, PurchaseRequestRepository>();
services.AddScoped<IMonthlyPlanRepository, MonthlyPlanRepository>();

services.AddScoped<PurchaseOrderService>();
services.AddScoped<PurchaseRequestService>();
services.AddScoped<InboundRequestService>();
services.AddScoped<MonthlyPurchasePlanService>();

services.AddEventHandler<PurchaseOrderReceived, ReceivingUpdates>();
services.AddEventHandler<InboundRequestReceived, ReceivingUpdates>();
services.AddEventHandler<ReceivingCancelDecided, ReceivingUpdates>();

var app = builder.Build();

await app.InitializeMmsServiceAsync();
app.UseMmsService();
app.Run();
