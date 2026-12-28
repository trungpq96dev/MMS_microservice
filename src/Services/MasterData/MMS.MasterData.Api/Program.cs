
var builder  = WebApplication.CreateBuilder(args).AddMmsService("mms-masterdata");
var services = builder.Services;

services.AddSingleton(Policies.Permissions);
services.AddReplicatedPermissions();

services.AddScoped<IDepartmentRepository, DepartmentRepository>();
services.AddScoped<IWarehouseRepository, WarehouseRepository>();
services.AddScoped<IMaterialRepository, MaterialRepository>();
services.AddScoped<ISupplierRepository, SupplierRepository>();
services.AddScoped<ICategoryRepository, CategoryRepository>();
services.AddScoped<IUnitRepository, UnitRepository>();
services.AddScoped<IShortageReasonRepository, ShortageReasonRepository>();
services.AddScoped<ILookupRepository, LookupRepository>();
services.AddScoped<IUserReplicaRepository, UserReplicaRepository>();

services.AddScoped<DepartmentService>();
services.AddScoped<WarehouseService>();
services.AddScoped<MaterialService>();
services.AddScoped<MaterialRoutingService>();
services.AddScoped<SupplierService>();
services.AddScoped<CategoryService>();
services.AddScoped<UnitService>();
services.AddScoped<ShortageReasonService>();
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
