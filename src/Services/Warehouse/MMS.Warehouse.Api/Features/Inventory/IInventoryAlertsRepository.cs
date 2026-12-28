namespace MMS.Warehouse.Features.Inventory;

public interface IInventoryAlertsRepository
{
    Task<IReadOnlyList<ExpiryAlertDto>> GetExpiryAlertsAsync(
        int? warehouseId, int daysAhead, CancellationToken ct = default);

    Task<IReadOnlyList<AgingStockDto>> GetAgingReportAsync(
        int? warehouseId, CancellationToken ct = default);

    Task<SplitPackageResultDto> SplitPackageAsync(
        int packageId, decimal splitQty, int? newBinId, CancellationToken ct = default);
}
