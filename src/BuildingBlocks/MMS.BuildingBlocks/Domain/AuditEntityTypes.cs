namespace MMS.BuildingBlocks;

/// <summary>Loại đối tượng trong audit log (spec 13.1 EntityType).</summary>
public static class AuditEntityTypes
{
    public const string User             = "User";
    public const string Role             = "Role";
    public const string Material         = "Material";
    public const string MaterialCategory = "MaterialCategory";
    public const string UnitOfMeasure    = "UnitOfMeasure";
    public const string ShortageReason  = "ShortageReason";
    public const string Department       = "Department";
    public const string Warehouse        = "Warehouse";
    public const string WarehouseBin     = "WarehouseBin";
    public const string Supplier         = "Supplier";

    public const string IssueRequest      = "IssueRequest";
    public const string DepartmentBudget  = "DepartmentBudget";
    public const string PickingSession    = "PickingSession";
    public const string IssueTransaction  = "IssueTransaction";
    public const string Package           = "Package";
    public const string PurchaseOrder     = "PurchaseOrder";
    public const string GoodsReceipt      = "GoodsReceipt";
    public const string StockTransfer     = "StockTransfer";
    public const string SapImportBatch    = "SapImportBatch";
    public const string FiscalPeriod          = "FiscalPeriod";
    public const string InboundRequest        = "InboundRequest";
    public const string ReceivingDiscrepancy  = "ReceivingDiscrepancy";
    public const string IqcInspection         = "IqcInspection";
    public const string PutAwayTask           = "PutAwayTask";
    public const string VendorReturn          = "VendorReturn";
    public const string StocktakeSession      = "StocktakeSession";

    /// <summary>
    /// Tên tiếng Việt để ghép vào thông báo cho người dùng. Hằng ở trên giữ
    /// nguyên tiếng Anh vì nó được ghi xuống cột EntityType của audit log và
    /// dùng để lọc — đổi chữ ở đó là làm hỏng dữ liệu lịch sử.
    /// </summary>
    public static string Label(string entityType) => entityType switch
    {
        User                 => "user",
        Role                 => "role",
        Material             => "material",
        MaterialCategory     => "material category",
        UnitOfMeasure        => "unit of measure",
        ShortageReason       => "shortage reason",
        Department           => "department",
        Warehouse            => "warehouse",
        WarehouseBin         => "warehouse bin",
        Supplier             => "supplier",
        IssueRequest         => "issue request",
        DepartmentBudget     => "department budget",
        PickingSession       => "picking session",
        IssueTransaction     => "issue transaction",
        Package              => "package",
        StockTransfer        => "stock transfer",
        SapImportBatch       => "SAP import batch",
        FiscalPeriod         => "fiscal period",
        InboundRequest       => "inbound request",
        ReceivingDiscrepancy => "receiving discrepancy",
        IqcInspection        => "IQC inspection",
        PutAwayTask          => "put-away task",
        VendorReturn         => "vendor return",
        StocktakeSession     => "stocktake session",
        _                    => entityType,
    };
}
