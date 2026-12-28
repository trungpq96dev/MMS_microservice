using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Sap;

/// <summary>
/// Đối chiếu SAP và đóng kỳ kế toán (spec 12).
///
/// Đọc thì mở cho kế toán, PM và admin; mọi thứ ghi xuống — nạp file, điều
/// chỉnh, đóng kỳ — đều là việc của kế toán.
/// </summary>
[ApiController]
[Route("api/sap")]
[Authorize(Policy = Policies.SapRead)]
[Produces("application/json")]
public sealed class SapController : ControllerBase
{
    /// <summary>
    /// Trần dung lượng file nhận vào. File đối chiếu một tháng của nhà máy này
    /// cỡ vài trăm KB; con số 10 MB đủ rộng, và chặn trước khi đọc nghĩa là một
    /// file nhầm 2 GB không kéo cả API xuống theo.
    /// </summary>
    private const long MaxFileSizeBytes = 10 * 1024 * 1024;

    private readonly SapReconciliationService _sap;

    public SapController(SapReconciliationService sap) => _sap = sap;

    // ------------------------------------------------------------ kỳ kế toán --

    [HttpGet("periods")]
    public async Task<ActionResult<IReadOnlyList<FiscalPeriodDto>>> GetPeriodsAsync(
        CancellationToken cancellationToken) =>
        Ok(await _sap.GetPeriodsAsync(cancellationToken));

    [HttpPost("periods")]
    [Authorize(Policy = Policies.SapWrite)]
    public async Task<ActionResult<FiscalPeriodDto>> CreatePeriodAsync(
        [FromBody] CreatePeriodRequest request, CancellationToken cancellationToken)
    {
        var period = await _sap.CreatePeriodAsync(request, cancellationToken);

        return CreatedAtAction(nameof(GetPeriodsAsync), new { }, period);
    }

    /// <summary>Đóng kỳ. Chặn nếu còn dòng lệch vượt ngưỡng chưa xử lý (OQ-09).</summary>
    [HttpPost("periods/{periodId:int}/close")]
    [Authorize(Policy = Policies.SapClose)]
    public async Task<ActionResult<FiscalPeriodDto>> ClosePeriodAsync(
        int periodId, [FromBody] ClosePeriodRequest request, CancellationToken cancellationToken) =>
        Ok(await _sap.ClosePeriodAsync(periodId, request, cancellationToken));

    /// <summary>Mở lại kỳ đã đóng kèm lý do bắt buộc và lưu lịch sử (v2 Mục 3.10).</summary>
    [HttpPost("periods/{periodId:int}/reopen")]
    [Authorize(Policy = Policies.SapClose)]
    public async Task<ActionResult<FiscalPeriodDto>> ReopenPeriodAsync(
        int periodId, [FromBody] ReopenPeriodRequest request, CancellationToken cancellationToken) =>
        Ok(await _sap.ReopenPeriodAsync(periodId, request, cancellationToken));

    /// <summary>Lịch sử đóng / mở lại kỳ kế toán.</summary>
    [HttpGet("periods/histories")]
    public async Task<ActionResult<IReadOnlyList<FiscalPeriodHistoryDto>>> GetPeriodHistoriesAsync(
        [FromQuery] int? fiscalPeriodId, CancellationToken cancellationToken) =>
        Ok(await _sap.GetPeriodHistoriesAsync(fiscalPeriodId, cancellationToken));

    // ---------------------------------------------------------------- nạp file --

    [HttpGet("batches")]
    public async Task<ActionResult<PagedResult<SapImportBatchDto>>> GetBatchesAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] int? fiscalPeriodId,
        CancellationToken cancellationToken) =>
        Ok(await _sap.SearchBatchesAsync(query, fiscalPeriodId, cancellationToken));

    [HttpGet("batches/{batchId:int}")]
    public async Task<ActionResult<SapImportResultDto>> GetBatchAsync(
        int batchId, CancellationToken cancellationToken) =>
        Ok(await _sap.GetBatchAsync(batchId, cancellationToken));

    /// <summary>Các dòng của file; `onlyInvalid=true` để xem riêng dòng hỏng.</summary>
    [HttpGet("batches/{batchId:int}/rows")]
    public async Task<ActionResult<IReadOnlyList<SapImportDetailDto>>> GetRowsAsync(
        int batchId, [FromQuery] bool? onlyInvalid, CancellationToken cancellationToken) =>
        Ok(await _sap.GetBatchRowsAsync(batchId, onlyInvalid, cancellationToken));

    /// <summary>Nạp file SAP dạng .xlsx, .csv hoặc .txt (spec 12.1 bước 3).</summary>
    [HttpPost("import")]
    [Authorize(Policy = Policies.SapWrite)]
    [RequestSizeLimit(MaxFileSizeBytes)]
    public async Task<ActionResult<SapImportResultDto>> ImportAsync(
        IFormFile file,
        [FromForm] string? periodCode,
        [FromForm] string? notes,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { code = "SAP_EMPTY_FILE", detail = "No file selected or the file is empty." });
        }

        await using var content = file.OpenReadStream();

        var result = await _sap.ImportAsync(
            file.FileName, content, file.Length,
            new ImportSapFileRequest(periodCode, notes), cancellationToken);

        return Ok(result);
    }

    // ---------------------------------------------------------------- đối chiếu --

    /// <summary>Chạy một lượt đối chiếu. Gọi lại sau điều chỉnh thì sinh lượt mới.</summary>
    [HttpPost("batches/{batchId:int}/reconcile")]
    [Authorize(Policy = Policies.SapWrite)]
    public async Task<ActionResult<ReconciliationSummaryDto>> ReconcileAsync(
        int batchId, CancellationToken cancellationToken) =>
        Ok(await _sap.ReconcileAsync(batchId, cancellationToken));

    /// <summary>Kết quả của một lượt; bỏ trống `runNumber` thì lấy lượt gần nhất.</summary>
    [HttpGet("batches/{batchId:int}/reconciliation")]
    public async Task<ActionResult<ReconciliationSummaryDto>> GetReconciliationAsync(
        int batchId, [FromQuery] int? runNumber, CancellationToken cancellationToken) =>
        Ok(await _sap.GetSummaryAsync(batchId, runNumber, cancellationToken));

    // --------------------------------------------------------------- điều chỉnh --

    [HttpGet("batches/{batchId:int}/adjustments")]
    public async Task<ActionResult<IReadOnlyList<AccountingAdjustmentDto>>> GetAdjustmentsAsync(
        int batchId, CancellationToken cancellationToken) =>
        Ok(await _sap.GetAdjustmentsAsync(batchId, cancellationToken));

    [HttpPost("batches/{batchId:int}/adjustments")]
    [Authorize(Policy = Policies.SapAdjust)]
    public async Task<ActionResult<AccountingAdjustmentDto>> CreateAdjustmentAsync(
        int batchId, [FromBody] CreateAdjustmentRequest request, CancellationToken cancellationToken) =>
        Ok(await _sap.CreateAdjustmentAsync(batchId, request, cancellationToken));

    // -------------------------------------------------------------- xuất file --

    /// <summary>File số liệu MMS để PM tải lên SAP (spec 12.1 bước 10).</summary>
    [HttpGet("batches/{batchId:int}/export")]
    public async Task<IActionResult> ExportAsync(int batchId, CancellationToken cancellationToken)
    {
        var (fileName, content) = await _sap.ExportAsync(batchId, cancellationToken);

        return File(content, "text/csv", fileName);
    }
}
