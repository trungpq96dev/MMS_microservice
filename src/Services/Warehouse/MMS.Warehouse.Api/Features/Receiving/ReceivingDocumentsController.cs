using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Receiving;

/// <summary>
/// Các đường dẫn nằm dưới đơn mua và phiếu nhập nhưng dữ liệu thuộc kho: kiện,
/// nhận hàng, sai lệch, gợi ý mua theo tồn. Gateway tách riêng chúng về đây.
/// </summary>
[ApiController]
[Authorize]
[Route("api")]
public sealed class ReceivingDocumentsController(
    InboundReceivingService inbound,
    IReceivingOrderRepository orders,
    ReceivingDiscrepancyService discrepancies,
    IUnitOfWork uow,
    IDateTimeProvider clock) : ControllerBase
{
    [HttpGet("purchase-orders/{id:int}/packages")]
    [Authorize(Policy = Policies.PurchaseOrderRead)]
    public async Task<ActionResult<IReadOnlyList<PackageDto>>> GetOrderPackagesAsync(int id, CancellationToken cancellationToken) =>
        Ok((await orders.GetPackagesByOrderAsync(id, cancellationToken)).Select(p => new PackageDto(
            p.Id, p.PackageNumber, p.MaterialId, p.MaterialCode ?? "", p.MaterialName ?? "", p.WarehouseCode ?? "", p.BinCode,
            p.LotNumber, p.LotReceiptDate, p.Quantity, p.Status, PackageStatuses.Label(p.Status))).ToList());

    [HttpGet("inbound-requests/{id:int}/packages")]
    [Authorize(Policy = Policies.RequestRead)]
    public async Task<ActionResult<IReadOnlyList<PackageDto>>> GetInboundPackagesAsync(int id, CancellationToken cancellationToken) =>
        Ok(await inbound.GetPackagesAsync(id, cancellationToken));

    [HttpPost("inbound-requests/{id:int}/receive")]
    [Authorize(Policy = Policies.Receiving)]
    public async Task<ActionResult<InboundOrderDetailDto>> ReceiveAsync(
        int id, [FromBody] ConfirmInboundReceiveInput input, CancellationToken cancellationToken) =>
        Ok(await inbound.ConfirmReceiveAsync(id, input, cancellationToken));

    [HttpGet("inbound-requests/{id:int}/discrepancies")]
    [Authorize(Policy = Policies.RequestRead)]
    public async Task<ActionResult<IReadOnlyList<ReceivingDiscrepancyDto>>> GetDiscrepanciesAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await discrepancies.GetBySourceAsync(ReceivingDiscrepancyService.SourceInboundRequest, id, cancellationToken));

    [HttpPost("inbound-requests/{id:int}/discrepancies")]
    [Authorize(Policy = Policies.Receiving)]
    public async Task<ActionResult<ReceivingDiscrepancyDto>> RecordDiscrepancyAsync(
        int id, [FromBody] RecordReceivingDiscrepancyRequest request, CancellationToken cancellationToken) =>
        Ok(await discrepancies.RecordForInboundRequestAsync(id, request, cancellationToken));

    [HttpGet("purchase-requests/low-stock-suggestions")]
    [Authorize(Policy = Policies.PurchaseOrderRead)]
    public async Task<ActionResult<IReadOnlyList<LowStockSuggestionDto>>> LowStockAsync(
        [FromQuery] int warehouseId, CancellationToken cancellationToken) =>
        Ok((await uow.QuerySpAsync<LowStockSuggestionDto>(
            "dbo.usp_PurchaseRequests_GetLowStockSuggestions", new { WarehouseId = warehouseId }, cancellationToken)).ToList());

    [HttpGet("po-month/suggestions")]
    [Authorize(Policy = Policies.PurchaseOrderRead)]
    public async Task<ActionResult<IReadOnlyList<MonthlyPlanSuggestionDto>>> MonthlyPlanAsync(
        [FromQuery] int warehouseId, CancellationToken cancellationToken) =>
        Ok((await uow.QuerySpAsync<MonthlyPlanSuggestionDto>(
            "dbo.usp_PoMonth_SuggestItems",
            new { WarehouseId = warehouseId, LookbackFromUtc = clock.UtcNow.AddMonths(-3) }, cancellationToken)).ToList());
}

public sealed record LowStockSuggestionDto(
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal StandardPrice,
    decimal CurrentStock,
    decimal MinStockLevel,
    decimal ExpectedQuantity,
    decimal SuggestedQuantity);

public sealed record MonthlyPlanSuggestionDto(
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int? SupplierId,
    decimal UnitPrice,
    decimal CurrentStock,
    decimal MinStockLevel,
    decimal ExpectedQuantity,
    decimal AvgMonthlyUsage,
    decimal SuggestedQuantity);
