namespace MMS.Warehouse.Features.Inventory;

public sealed class InventoryAlertsRepository : IInventoryAlertsRepository
{
    private readonly IUnitOfWork _uow;

    public InventoryAlertsRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<IReadOnlyList<ExpiryAlertDto>> GetExpiryAlertsAsync(
        int? warehouseId, int daysAhead, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<ExpiryAlertRow>(
            "dbo.usp_Inventory_GetExpiryAlerts",
            new { WarehouseId = warehouseId, DaysAhead = daysAhead },
            ct);
        return [.. rows.Select(r => new ExpiryAlertDto(
            r.LotId, r.LotNumber, r.MaterialId, r.MaterialCode, r.MaterialName, r.UomCode,
            r.PickingStrategy, r.WarehouseId, r.WarehouseCode, r.BinCode,
            DateOnly.FromDateTime(r.ReceiptDate), DateOnly.FromDateTime(r.ExpiryDate),
            r.DaysRemaining, r.OnHandQuantity, r.AvailableQuantity, r.AlertLevel))];
    }

    public async Task<IReadOnlyList<AgingStockDto>> GetAgingReportAsync(
        int? warehouseId, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<AgingStockRow>(
            "dbo.usp_Inventory_GetAgingReport",
            new { WarehouseId = warehouseId },
            ct);
        return [.. rows.Select(r => new AgingStockDto(
            r.LotId, r.LotNumber, r.MaterialId, r.MaterialCode, r.MaterialName, r.UomCode,
            r.WarehouseId, r.WarehouseCode, r.BinCode,
            DateOnly.FromDateTime(r.ReceiptDate),
            r.AgeDays, r.AgeBucket, r.OnHandQuantity, r.AvailableQuantity, r.StockValue))];
    }

    public Task<SplitPackageResultDto> SplitPackageAsync(
        int packageId, decimal splitQty, int? newBinId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<SplitPackageResultDto>(
            "dbo.usp_Packages_Split",
            new { PackageId = packageId, SplitQty = splitQty, NewBinId = newBinId },
            ct)!;

    private sealed class ExpiryAlertRow
    {
        public int      LotId { get; set; }
        public string   LotNumber { get; set; } = string.Empty;
        public int      MaterialId { get; set; }
        public string   MaterialCode { get; set; } = string.Empty;
        public string   MaterialName { get; set; } = string.Empty;
        public string   UomCode { get; set; } = string.Empty;
        public string   PickingStrategy { get; set; } = "FIFO";
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string?  BinCode { get; set; }
        public DateTime ReceiptDate { get; set; }
        public DateTime ExpiryDate { get; set; }
        public int      DaysRemaining { get; set; }
        public decimal  OnHandQuantity { get; set; }
        public decimal  AvailableQuantity { get; set; }
        public string   AlertLevel { get; set; } = string.Empty;
    }

    private sealed class AgingStockRow
    {
        public int      LotId { get; set; }
        public string   LotNumber { get; set; } = string.Empty;
        public int      MaterialId { get; set; }
        public string   MaterialCode { get; set; } = string.Empty;
        public string   MaterialName { get; set; } = string.Empty;
        public string   UomCode { get; set; } = string.Empty;
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string?  BinCode { get; set; }
        public DateTime ReceiptDate { get; set; }
        public int      AgeDays { get; set; }
        public string   AgeBucket { get; set; } = string.Empty;
        public decimal  OnHandQuantity { get; set; }
        public decimal  AvailableQuantity { get; set; }
        public decimal  StockValue { get; set; }
    }
}
