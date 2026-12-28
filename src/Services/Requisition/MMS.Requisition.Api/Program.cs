
var builder  = WebApplication.CreateBuilder(args).AddMmsService("mms-requisition");
var services = builder.Services;

services.AddSingleton(Policies.Permissions);
services.AddReplicatedPermissions();
services.AddReplica<UserChanged>("dbo.UserReplicas");
services.AddReplica<DepartmentChanged>("dbo.DepartmentReplicas");
services.AddReplica<MaterialChanged>("dbo.MaterialReplicas");
services.AddReplica<UnitOfMeasureChanged>("dbo.UnitReplicas");
services.AddReplica<WarehouseChanged>("dbo.WarehouseReplicas");

services.AddScoped<IUserRepository, UserRepository>();
services.AddScoped<IDepartmentRepository, DepartmentRepository>();
services.AddScoped<IMaterialRepository, MaterialRepository>();
services.AddScoped<IWarehouseRepository, WarehouseRepository>();
services.AddScoped<IIssueRequestRepository, IssueRequestRepository>();
services.AddScoped<IIssueApprovalRuleRepository, IssueApprovalRuleRepository>();
services.AddScoped<IBudgetRepository, BudgetRepository>();
services.AddSingleton<IMasterExcelCodec, ClosedXmlMasterExcelCodec>();

services.AddScoped<MaterialRoutingService>();
services.AddScoped<IssueApprovalRuleService>();
services.AddScoped<IssueRequestAccessPolicy>();
services.AddScoped<BudgetService>();
services.AddScoped<IssueRequestService>();

services.AddEventHandler<PickingProgressChanged, IssueFulfillment>();
services.AddEventHandler<GoodsIssued, IssueFulfillment>();
services.AddEventHandler<IssueCancelDecided, IssueFulfillment>();
services.AddEventHandler<BudgetTopUpApproved, BudgetTopUpHandler>();

var app = builder.Build();

await app.InitializeMmsServiceAsync();
app.UseMmsService();
app.Run();
