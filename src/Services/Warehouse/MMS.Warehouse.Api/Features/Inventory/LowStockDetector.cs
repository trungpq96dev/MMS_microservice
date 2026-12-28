namespace MMS.Warehouse.Features.Inventory;

public sealed class LowStockDetector(IInventoryRepository inventory, IOutbox outbox)
{
    /// <summary>Gọi trong transaction xuất kho, sau khi đã trừ tồn.</summary>
    public async Task CheckAsync(int warehouseId, IEnumerable<int> materialIds, CancellationToken ct)
    {
        foreach (var materialId in materialIds.Distinct())
        {
            var balance = await inventory.GetBalanceAsync(materialId, warehouseId, ct);

            if (balance?.MinStockLevel is { } minimum and > 0 && balance.AvailableQuantity < minimum)
            {
                await outbox.EnqueueAsync(
                    new LowStockDetected(materialId, warehouseId, balance.AvailableQuantity, minimum), ct);
            }
        }
    }
}
