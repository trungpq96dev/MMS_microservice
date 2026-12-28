using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Requisition.Features.Budgets;

/// <summary>Ngân sách theo phòng ban và kỳ (spec 4).</summary>
[Route("api/budgets")]
public sealed class BudgetsController : ApiControllerBase
{
    private readonly BudgetService _budgets;

    public BudgetsController(BudgetService budgets)
    {
        _budgets = budgets;
    }

    /// <summary>Danh sách kỳ ngân sách.</summary>
    [HttpGet("periods")]
    [Authorize(Policy = Policies.BudgetRead)]
    [ProducesResponseType(typeof(IReadOnlyList<BudgetPeriodDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<BudgetPeriodDto>>> GetPeriodsAsync(
        CancellationToken cancellationToken) =>
        Ok(await _budgets.GetPeriodsAsync(cancellationToken));

    /// <summary>Kỳ ngân sách đang mở cho hôm nay.</summary>
    [HttpGet("periods/current")]
    [Authorize(Policy = Policies.BudgetRead)]
    [ProducesResponseType(typeof(BudgetPeriodDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BudgetPeriodDto>> GetCurrentPeriodAsync(
        CancellationToken cancellationToken)
    {
        var period = await _budgets.GetCurrentPeriodAsync(cancellationToken);

        return Ok(new BudgetPeriodDto(
            period.Id, period.Code, period.Name, period.StartDate, period.EndDate, period.Status));
    }

    /// <summary>Mở kỳ ngân sách cho một năm, kèm ngân sách gốc của từng phòng.</summary>
    [HttpPost("periods")]
    [Authorize(Policy = Policies.BudgetAdjust)]
    [ProducesResponseType(typeof(BudgetPeriodDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<BudgetPeriodDto>> OpenPeriodAsync(
        [FromBody] OpenBudgetPeriodRequest request, CancellationToken cancellationToken) =>
        Ok(await _budgets.OpenPeriodAsync(request, cancellationToken));

    /// <summary>Cấp ngân sách cho phòng còn thiếu trong kỳ đã mở.</summary>
    [HttpPost("periods/{periodId:int}/allocations")]
    [Authorize(Policy = Policies.BudgetAdjust)]
    [ProducesResponseType(typeof(BudgetPeriodDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<BudgetPeriodDto>> AllocateAsync(
        int periodId, [FromBody] AllocateBudgetRequest request, CancellationToken cancellationToken) =>
        Ok(await _budgets.AllocateAsync(periodId, request, cancellationToken));

    /// <summary>Số dư ngân sách các phòng ban, đủ sáu con số của spec 4.2.</summary>
    [HttpGet]
    [Authorize(Policy = Policies.BudgetRead)]
    [ProducesResponseType(typeof(PagedResult<DepartmentBudgetDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<DepartmentBudgetDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] int? periodId,
        [FromQuery] int? departmentId,
        CancellationToken cancellationToken) =>
        Ok(await _budgets.SearchAsync(query, periodId, departmentId, cancellationToken));

    /// <summary>Sổ cái ngân sách của một phòng ban trong một kỳ.</summary>
    [HttpGet("{departmentId:int}/periods/{periodId:int}/transactions")]
    [Authorize(Policy = Policies.BudgetRead)]
    [ProducesResponseType(typeof(PagedResult<BudgetTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<BudgetTransactionDto>>> GetTransactionsAsync(
        int departmentId,
        int periodId,
        [FromQuery] PagedQuery query,
        [FromQuery] string? type,
        CancellationToken cancellationToken) =>
        Ok(await _budgets.GetTransactionsAsync(query, departmentId, periodId, type, cancellationToken));

    /// <summary>
    /// Đối soát số dư với sổ cái. Mọi dòng phải có isMatched = true;
    /// đây là tiêu chí nghiệm thu của Phase 2.
    /// </summary>
    [HttpGet("reconciliation")]
    [Authorize(Policy = Policies.BudgetRead)]
    [ProducesResponseType(typeof(IReadOnlyList<BudgetReconciliationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<BudgetReconciliationDto>>> ReconcileAsync(
        [FromQuery] int? periodId, CancellationToken cancellationToken) =>
        Ok(await _budgets.ReconcileAsync(periodId, cancellationToken));

    /// <summary>Kế toán điều chỉnh ngân sách, bắt buộc có lý do.</summary>
    [HttpPost("adjustments")]
    [Authorize(Policy = Policies.BudgetAdjust)]
    [ProducesResponseType(typeof(DepartmentBudgetDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<DepartmentBudgetDto>> AdjustAsync(
        [FromBody] AdjustBudgetRequest request, CancellationToken cancellationToken) =>
        Ok(await _budgets.AdjustAsync(request, cancellationToken));

    /// <summary>Kiểm tra ngân sách theo tháng, phòng ban, Cost Center, WBS và đầu mối liên hệ.</summary>
    [HttpGet("monthly-check")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<MonthlyBudgetCheckDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MonthlyBudgetCheckDto>>> GetMonthlyCheckAsync(
        [FromQuery] string? month,
        [FromQuery] int? departmentId,
        [FromQuery] string? q,
        CancellationToken cancellationToken) =>
        Ok(await _budgets.GetMonthlyCheckAsync(month, departmentId, q, cancellationToken));

    /// <summary>Truy vết WBS & Cost Center đã gắn vào Request nào, Part nào, SL và thành tiền.</summary>
    [HttpGet("wbs-usage")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<WbsUsageTraceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<WbsUsageTraceDto>>> GetWbsUsageTraceAsync(
        [FromQuery] string? month,
        [FromQuery] int? departmentId,
        [FromQuery] string? costCenterCode,
        [FromQuery] string? wbsCode,
        [FromQuery] string? requestNumber,
        [FromQuery] string? material,
        CancellationToken cancellationToken) =>
        Ok(await _budgets.GetWbsUsageTraceAsync(
            month, departmentId, costCenterCode, wbsCode, requestNumber, material, cancellationToken));

    /// <summary>Danh mục Cost Center đang hoạt động.</summary>
    [HttpGet("cost-centers")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<CostCenterDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CostCenterDto>>> GetCostCentersAsync(
        [FromQuery] int? departmentId, CancellationToken cancellationToken) =>
        Ok(await _budgets.GetCostCentersAsync(departmentId, cancellationToken));

    /// <summary>Danh mục mã WBS đang hoạt động.</summary>
    [HttpGet("wbs-codes")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<WbsCodeDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<WbsCodeDto>>> GetWbsCodesAsync(
        [FromQuery] int? departmentId,
        [FromQuery] int? costCenterId,
        CancellationToken cancellationToken) =>
        Ok(await _budgets.GetWbsCodesAsync(departmentId, costCenterId, cancellationToken));

    /// <summary>Tạo mới mã WBS (Kế toán / Admin).</summary>
    [HttpPost("wbs-codes")]
    [Authorize(Policy = Policies.BudgetAdjust)]
    [ProducesResponseType(typeof(WbsCodeDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<WbsCodeDto>> CreateWbsCodeAsync(
        [FromBody] CreateWbsCodeRequest request, CancellationToken cancellationToken) =>
        Ok(await _budgets.CreateWbsCodeAsync(request, cancellationToken));

    /// <summary>Gửi yêu cầu xin bổ sung ngân sách (Top-up) tới đầu mối phụ trách.</summary>
    [HttpPost("topup-request")]
    [Authorize]
    [ProducesResponseType(typeof(BudgetTopUpRequestResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BudgetTopUpRequestResultDto>> RequestTopUpAsync(
        [FromBody] BudgetTopUpRequestInput request, CancellationToken cancellationToken) =>
        Ok(await _budgets.RequestTopUpAsync(request, cancellationToken));
}
