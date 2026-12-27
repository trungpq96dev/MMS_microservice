namespace MMS.Contracts;

/// <summary>Tên thuộc tính trùng tên cột của bảng bản sao ở bên nhận.</summary>
public sealed record MaterialChanged(
    int Id, string MaterialCode, string MaterialName, string? Description,
    int CategoryId, int UomId, int? SupplierId,
    int? DefaultWarehouseId, int? DestinationWarehouseId, int? DefaultBinId,
    DateOnly? ExpiryDate, string MaterialRoutingType,
    bool BudgetRequired, bool PackingRequired, decimal MasterMaterialSize, bool AllowSizeRounding,
    bool FIFORequired, decimal StandardPrice, decimal? MinStockLevel, bool IsActive,
    string PickingStrategy) : IIntegrationEvent
{
    public static string RoutingKey => "masterdata.material.changed";
}

public sealed record UnitOfMeasureChanged(int Id, string Code, string Name, bool IsActive) : IIntegrationEvent
{
    public static string RoutingKey => "masterdata.unit.changed";
}

public sealed record WarehouseChanged(int Id, string Code, string Name, string WarehouseType, bool IsActive)
    : IIntegrationEvent
{
    public static string RoutingKey => "masterdata.warehouse.changed";
}

public sealed record WarehouseBinChanged(
    int Id, int WarehouseId, string Code, string? Name, string? ZoneCode, string? RackCode, string? ShelfLevel,
    string BinPurpose, bool IsActive) : IIntegrationEvent
{
    public static string RoutingKey => "masterdata.bin.changed";
}

public sealed record ShortageReasonChanged(
    int Id, string Code, string NameEn, string NameVi, string Scope, int SortOrder, bool IsActive) : IIntegrationEvent
{
    public static string RoutingKey => "masterdata.shortage-reason.changed";
}

public sealed record SupplierChanged(
    int Id, string Code, string Name, string? ContactName, string? Email, string? Phone, string? Address, bool IsActive)
    : IIntegrationEvent
{
    public static string RoutingKey => "masterdata.supplier.changed";
}

public sealed record MaterialCategoryChanged(int Id, string Code, string Name, bool IsActive) : IIntegrationEvent
{
    public static string RoutingKey => "masterdata.category.changed";
}
