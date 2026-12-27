using MMS.MasterData;

var builder  = WebApplication.CreateBuilder(args).AddMmsService("mms-masterdata");
var services = builder.Services;

services.AddReplicatedPermissions();

services.AddScoped<IDepartmentRepository, DepartmentRepository>();
services.AddScoped<IWarehouseRepository, WarehouseRepository>();
services.AddScoped<IMaterialRepository, MaterialRepository>();
services.AddScoped<IMasterCatalogRepository, MasterCatalogRepository>();
services.AddScoped<ILookupRepository, LookupRepository>();
services.AddScoped<IUserReplicaRepository, UserReplicaRepository>();

services.AddScoped<OrganizationService>();
services.AddScoped<MaterialService>();
services.AddScoped<MaterialRoutingService>();
services.AddScoped<MasterCatalogService>();
services.AddScoped<LookupService>();

services.AddScoped<MasterDataEvents>();
services.AddScoped<ISnapshotSource, MasterDataSnapshot>();
services.AddEventHandler<UserChanged, UserChangedHandler>();

services.AddSingleton<IMasterExcelCodec, ClosedXmlMasterExcelCodec>();
services.AddScoped<MasterImportStore>();
services.AddScoped<MasterDataExcelService>();

var app = builder.Build();

await app.InitializeMmsServiceAsync();
app.UseMmsService();
app.Run();
