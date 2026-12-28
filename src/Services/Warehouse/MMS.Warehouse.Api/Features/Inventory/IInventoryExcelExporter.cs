namespace MMS.Warehouse.Features.Inventory;

/// <summary>Xuất file Excel (.xlsx) định dạng đẹp cho báo cáo đối soát tồn kho theo ngày.</summary>
public interface IInventoryExcelExporter
{
    byte[] ExportDailyReconciliation(
        InventoryDailyReconciliationDto data,
        string? warehouseLabel,
        string? materialFilter,
        int tzOffsetMinutes);
}
