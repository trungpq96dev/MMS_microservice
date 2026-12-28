using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Procurement.Features.MonthlyPlans;

/// <summary>Kế hoạch đặt hàng theo tháng (PO Month - Monthly Purchase Plans).</summary>
[ApiController]
[Route("api/po-month")]
[Authorize(Policy = Policies.PurchaseOrderRead)]
[Produces("application/json")]
public sealed class MonthlyPurchasePlansController : ControllerBase
{
    private readonly MonthlyPurchasePlanService _service;

    public MonthlyPurchasePlansController(MonthlyPurchasePlanService service) => _service = service;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MonthlyPlanListItemDto>>> SearchAsync(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] int? warehouseId,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        Ok(await _service.SearchAsync(year, month, warehouseId, status, cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<MonthlyPlanDetailDto>> GetAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.GetAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<MonthlyPlanDetailDto>> CreateAsync(
        [FromBody] CreateMonthlyPlanInput input, CancellationToken cancellationToken)
    {
        var created = await _service.CreateAsync(input, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<MonthlyPlanDetailDto>> UpdateAsync(
        int id, [FromBody] UpdateMonthlyPlanInput input, CancellationToken cancellationToken) =>
        Ok(await _service.UpdateAsync(id, input, cancellationToken));

    [HttpPost("{id:int}/submit")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<MonthlyPlanDetailDto>> SubmitAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.SubmitAsync(id, cancellationToken));

    [HttpPost("{id:int}/approve")]
    [Authorize(Policy = Policies.PurchaseRequestApprove)]
    public async Task<ActionResult<MonthlyPlanDetailDto>> ApproveAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.ApproveAsync(id, cancellationToken));

    [HttpPost("{id:int}/close")]
    [Authorize(Policy = Policies.PurchaseRequestApprove)]
    public async Task<ActionResult<MonthlyPlanDetailDto>> CloseAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.CloseAsync(id, cancellationToken));

    /// <summary>1-click gom các dòng kế hoạch đã duyệt theo Nhà cung cấp để sinh PO hàng loạt.</summary>
    [HttpPost("{id:int}/create-purchase-orders")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<IReadOnlyList<PurchaseOrderDto>>> CreatePurchaseOrdersAsync(
        int id, [FromBody] CreatePosFromMonthlyPlanInput input, CancellationToken cancellationToken) =>
        Ok(await _service.CreatePurchaseOrdersAsync(id, input, cancellationToken));

    /// <summary>Gom các dòng kế hoạch đã duyệt theo Nhà cung cấp để tạo Inbound Orders (Draft).</summary>
    [HttpPost("{id:int}/generate-inbound-requests")]
    [Authorize(Policy = Policies.InboundRequestCreate)]
    public async Task<ActionResult<IReadOnlyList<InboundRequestDetailDto>>> GenerateInboundRequestsAsync(
        int id, [FromBody] CreatePosFromMonthlyPlanInput input, CancellationToken cancellationToken) =>
        Ok(await _service.CreateInboundRequestsAsync(id, input, cancellationToken));
}
