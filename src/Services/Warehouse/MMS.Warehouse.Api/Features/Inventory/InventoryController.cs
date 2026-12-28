using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Inventory;

/// <summary>Tồn kho, lô hàng, kiện và sổ cái kho (spec 10).</summary>
[ApiController]
[Route("api/inventory")]
[Authorize(Policy = Policies.InventoryRead)]
[Produces("application/json")]
public sealed class InventoryController : ControllerBase
{
    private readonly InventoryService _inventory;
    private readonly PackageService   _packages;
    private readonly IInventoryExcelExporter _excelExporter;

    public InventoryController(
        InventoryService inventory,
        PackageService packages,
        IInventoryExcelExporter excelExporter)
    {
        _inventory     = inventory;
        _packages      = packages;
        _excelExporter = excelExporter;
    }

    /// <summary>Tồn theo vật tư và kho.</summary>
    [HttpGet("balances")]
    public async Task<ActionResult<PagedResult<InventoryBalanceDto>>> GetBalancesAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] int? materialId,
        [FromQuery] int? warehouseId,
        [FromQuery] bool belowMinOnly,
        CancellationToken cancellationToken) =>
        Ok(await _inventory.SearchBalancesAsync(query, materialId, warehouseId, belowMinOnly, cancellationToken));

    /// <summary>Các lô của một vật tư tại một kho, kèm thứ hạng FIFO.</summary>
    [HttpGet("lots")]
    public async Task<ActionResult<IReadOnlyList<InventoryLotDto>>> GetLotsAsync(
        [FromQuery] int materialId,
        [FromQuery] int warehouseId,
        CancellationToken cancellationToken) =>
        Ok(await _inventory.GetLotsAsync(materialId, warehouseId, cancellationToken));

    /// <summary>Sổ cái kho: mọi lần tồn thay đổi đều có một dòng (spec 10.2).</summary>
    [HttpGet("ledger")]
    public async Task<ActionResult<PagedResult<InventoryLedgerDto>>> GetLedgerAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] int? materialId,
        [FromQuery] int? warehouseId,
        [FromQuery] string? transactionType,
        CancellationToken cancellationToken) =>
        Ok(await _inventory.SearchLedgerAsync(query, materialId, warehouseId, transactionType, cancellationToken));

    /// <summary>Đối chiếu số dư với sổ cái và với tổng các lô (spec 10.3).</summary>
    [HttpGet("reconciliation")]
    public async Task<ActionResult<IReadOnlyList<InventoryReconciliationDto>>> ReconcileAsync(
        [FromQuery] int? warehouseId, CancellationToken cancellationToken) =>
        Ok(await _inventory.ReconcileAsync(warehouseId, cancellationToken));

    /// <summary>Tồn theo vị trí lưu trong kho (spec 10.1).</summary>
    [HttpGet("stock-by-bin")]
    public async Task<ActionResult<IReadOnlyList<BinStockDto>>> GetStockByBinAsync(
        [FromQuery] int? warehouseId, [FromQuery] int? materialId,
        CancellationToken cancellationToken) =>
        Ok(await _inventory.GetStockByBinAsync(warehouseId, materialId, cancellationToken));

    /// <summary>Danh sách kiện hàng, để in QR và tra khi demo trên laptop.</summary>
    [HttpGet("packages")]
    public async Task<ActionResult<PagedResult<PackageDto>>> GetPackagesAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] int? materialId,
        [FromQuery] int? warehouseId,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        Ok(await _packages.SearchAsync(query, materialId, warehouseId, status, cancellationToken));

    /// <summary>Một kiện theo mã QR.</summary>
    [HttpGet("packages/{packageNumber}")]
    public async Task<ActionResult<PackageDto>> GetPackageAsync(
        string packageNumber, CancellationToken cancellationToken) =>
        Ok(await _packages.GetByNumberAsync(packageNumber, cancellationToken));

    /// <summary>Stock xuất kho: KPI, tổng hợp xuất theo vật tư × kho, nhật ký xuất và phiếu xuất kho.</summary>
    [HttpGet("stock-outbound")]
    [Authorize(Policy = Policies.StockMovementRead)]
    public async Task<ActionResult<OutboundStockBoardDto>> GetOutboundStockAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] StockMovementFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _inventory.GetOutboundStockAsync(query, filter, cancellationToken));

    /// <summary>Ma trận xuất kho theo ngày trong kỳ: cột Out &amp; Stock còn lại mỗi ngày (chỉ các ngày có dữ liệu, không có tiền).</summary>
    [HttpGet("stock-outbound/daily-matrix")]
    [Authorize(Policy = Policies.StockMovementRead)]
    public async Task<ActionResult<OutboundDailyMatrixDto>> GetOutboundDailyMatrixAsync(
        [FromQuery] OutboundDailyMatrixFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _inventory.GetOutboundDailyMatrixAsync(filter, cancellationToken));

    /// <summary>Ma trận nhập kho theo ngày trong kỳ: cột In &amp; Stock còn lại mỗi ngày (không có tiền).</summary>
    [HttpGet("stock-inbound/daily-matrix")]
    [Authorize(Policy = Policies.StockMovementRead)]
    public async Task<ActionResult<InboundDailyMatrixDto>> GetInboundDailyMatrixAsync(
        [FromQuery] OutboundDailyMatrixFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _inventory.GetInboundDailyMatrixAsync(filter, cancellationToken));

    /// <summary>Ma trận đối soát tồn kho: Opening -&gt; (In / Out) theo ngày -&gt; Total In / Total Out / Closing.</summary>
    [HttpGet("daily-reconciliation")]
    public async Task<ActionResult<InventoryDailyReconciliationDto>> GetDailyReconciliationAsync(
        [FromQuery] InventoryDailyReconciliationFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _inventory.GetDailyReconciliationAsync(filter, cancellationToken));

    /// <summary>Xuất file Excel (.xlsx) kẻ khung đẹp cho bảng đối soát tồn kho theo ngày.</summary>
    [HttpGet("daily-reconciliation/export")]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ExportDailyReconciliationAsync(
        [FromQuery] InventoryDailyReconciliationFilter filter,
        [FromQuery] string? warehouseLabel,
        CancellationToken cancellationToken)
    {
        var data = await _inventory.GetDailyReconciliationAsync(filter, cancellationToken);
        var bytes = _excelExporter.ExportDailyReconciliation(
            data, warehouseLabel, filter.Material, filter.TzOffsetMinutes);
        var fileName = $"Inventory-Reconciliation-{data.FromDate:yyyy-MM-dd}-{data.ToDate:yyyy-MM-dd}.xlsx";
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }
}
