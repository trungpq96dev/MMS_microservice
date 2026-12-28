using Microsoft.Extensions.Logging;

namespace MMS.Warehouse.Features.Sap;

/// <summary>
/// Đối chiếu số liệu MMS với file SAP và đóng kỳ kế toán (spec 12).
///
/// Vòng đời một kỳ, theo đúng spec 12.1:
///
///   nạp file → đối chiếu → kế toán điều chỉnh → chạy lại → đóng kỳ → xuất file
///
/// Ba lựa chọn định hình lớp này:
///
/// 1. <b>Dòng hỏng được giữ lại, không vứt đi.</b> Nạp file xong mà chỉ báo
///    "47 dòng lỗi" thì người ta phải mở Excel dò tay. Mỗi dòng hỏng nằm lại
///    kèm số dòng và lý do (spec 12.3).
/// 2. <b>Chạy lại sinh lượt mới, không ghi đè.</b> Lịch sử đối soát là thứ kiểm
///    toán hỏi tới; đè lên lượt cũ là xóa mất bằng chứng rằng chênh lệch từng
///    tồn tại và đã được xử ra sao.
/// 3. <b>So theo vật tư, không theo kho.</b> File SAP là số liệu tổng hợp;
///    chuyển kho nội bộ làm tăng cả nhập lẫn xuất ở hai kho mà không đổi gì về
///    mặt kế toán. Gom theo kho rồi đem so sẽ báo lệch ở mọi vật tư từng chuyển
///    kho, trong khi không có gì lệch thật.
/// </summary>
public sealed class SapReconciliationService
{
    private readonly ISapRepository                      _sap;
    private readonly ISapFileParser                      _parser;
    private readonly IOutbox                             _outbox;
    private readonly IUnitOfWork                         _uow;
    private readonly ICurrentUser                        _currentUser;
    private readonly IAuditService                       _audit;
    private readonly IDateTimeProvider                   _clock;
    private readonly ILogger<SapReconciliationService>   _logger;

    public SapReconciliationService(
        ISapRepository sap,
        ISapFileParser parser,
        IOutbox outbox,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock,
        ILogger<SapReconciliationService> logger)
    {
        _sap          = sap;
        _parser       = parser;
        _outbox       = outbox;
        _uow          = uow;
        _currentUser  = currentUser;
        _audit        = audit;
        _clock        = clock;
        _logger       = logger;
    }

    // ----------------------------------------------------------- kỳ kế toán --

    public async Task<IReadOnlyList<FiscalPeriodDto>> GetPeriodsAsync(CancellationToken ct = default) =>
        [.. (await _sap.GetPeriodsAsync(ct)).Select(ToDto)];

    /// <summary>Mở một kỳ mới. Ngưỡng bỏ trống thì lấy mặc định của OQ-09.</summary>
    public Task<FiscalPeriodDto> CreatePeriodAsync(
        CreatePeriodRequest request, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            if (request.Month is < 1 or > 12)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Month must be between 1 and 12.");
            }

            if (request.Year is < 2000 or > 2100)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Invalid year.");
            }

            var code = $"{request.Year:D4}-{request.Month:D2}";

            if (await _sap.GetPeriodByCodeAsync(code, innerCt) is not null)
            {
                throw new BusinessRuleException(ErrorCodes.DuplicateCode, $"Fiscal period {code} already exists.");
            }

            var start = new DateOnly(request.Year, request.Month, 1);

            var period = new FiscalPeriod
            {
                PeriodCode              = code,
                Year                    = request.Year,
                Month                   = request.Month,
                StartDate               = start,
                EndDate                 = start.AddMonths(1).AddDays(-1),
                Status                  = FiscalPeriodStatuses.Open,
                QuantityTolerance       = request.QuantityTolerance       ?? DefaultQuantityTolerance,
                AmountTolerancePercent  = request.AmountTolerancePercent  ?? DefaultAmountTolerancePercent,
                AmountToleranceAbsolute = request.AmountToleranceAbsolute ?? DefaultAmountToleranceAbsolute,
            };

            period.Id = await _sap.InsertPeriodAsync(period, innerCt);

            await _audit.LogAsync(
                AuditActions.PeriodOpen, AuditEntityTypes.FiscalPeriod, period.Id,
                newValue: new { period.PeriodCode, period.StartDate, period.EndDate },
                description: $"Opened fiscal period {code}",
                cancellationToken: innerCt);

            return ToDto((await _sap.GetPeriodByIdAsync(period.Id, innerCt))!);
        }, cancellationToken: ct);

    /// <summary>
    /// Đóng kỳ. Chỉ đóng được khi mọi dòng lệch hoặc nằm trong ngưỡng, hoặc đã
    /// có điều chỉnh của kế toán (OQ-09).
    /// </summary>
    public Task<FiscalPeriodDto> ClosePeriodAsync(
        int periodId, ClosePeriodRequest request, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var period = await _sap.GetPeriodByIdAsync(periodId, innerCt)
                         ?? throw new NotFoundException(
                             WarehouseErrors.PeriodNotFound, "Fiscal period not found.");

            if (period.IsClosed)
            {
                throw new ConflictException(
                    WarehouseErrors.PeriodClosed, $"Fiscal period {period.PeriodCode} is already closed.");
            }

            var blocking = await CountBlockingAsync(period, innerCt);

            if (blocking.Count > 0)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.PeriodNotReadyToClose,
                        $"{blocking.Count} material(s) have unresolved variances exceeding tolerance: "
                        + $"{string.Join(", ", blocking.Codes.Take(5))}"
                        + (blocking.Codes.Count > 5 ? "…" : string.Empty)
                        + ". Post adjustments and re-run reconciliation before closing the period.")
                    .With("blockingCount", blocking.Count)
                    .With("materialCodes", blocking.Codes);
            }

            var now = _clock.UtcNow;

            // UPDATE có điều kiện Status = 'Open': hai người cùng bấm thì người
            // thứ hai nhận 0 dòng, không phải "đóng lần hai thành công".
            var affected = await _sap.ClosePeriodAsync(
                periodId, _currentUser.UserId!.Value, request.Note?.Trim(), now, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    WarehouseErrors.PeriodClosed, $"Fiscal period {period.PeriodCode} was just closed by another user.");
            }

            await _audit.LogAsync(
                AuditActions.PeriodClose, AuditEntityTypes.FiscalPeriod, periodId,
                oldValue: new { status = FiscalPeriodStatuses.Open },
                newValue: new { status = FiscalPeriodStatuses.Closed, note = request.Note },
                description: $"Closed fiscal period {period.PeriodCode}",
                cancellationToken: innerCt);

            _logger.LogInformation("Closed fiscal period {Period}.", period.PeriodCode);

            return ToDto((await _sap.GetPeriodByIdAsync(periodId, innerCt))!);
        }, cancellationToken: ct);

    /// <summary>
    /// Mở lại kỳ kế toán đã đóng (v2 Mục 3.10). Bắt buộc ghi rõ lý do và lưu vào
    /// FiscalPeriodHistories + AuditLogs.
    /// </summary>
    public Task<FiscalPeriodDto> ReopenPeriodAsync(
        int periodId, ReopenPeriodRequest request, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            if (string.IsNullOrWhiteSpace(request.Reason))
            {
                throw new BusinessRuleException(
                    ErrorCodes.ReasonRequired, "Reason for reopening the fiscal period is required.");
            }

            var period = await _sap.GetPeriodByIdAsync(periodId, innerCt)
                         ?? throw new NotFoundException(
                             WarehouseErrors.PeriodNotFound, "Fiscal period not found.");

            if (!period.IsClosed)
            {
                throw new BusinessRuleException(
                    WarehouseErrors.PeriodAlreadyOpen, $"Fiscal period {period.PeriodCode} is currently open.");
            }

            var now    = _clock.UtcNow;
            var reason = request.Reason.Trim();

            var affected = await _sap.ReopenPeriodAsync(
                periodId, _currentUser.UserId!.Value, reason, now, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    WarehouseErrors.PeriodAlreadyOpen, $"Fiscal period {period.PeriodCode} was just reopened by another user.");
            }

            await _audit.LogAsync(
                AuditActions.PeriodReopen, AuditEntityTypes.FiscalPeriod, periodId,
                oldValue: new { status = FiscalPeriodStatuses.Closed, period.ClosedAt, period.ClosedByFullName },
                newValue: new { status = FiscalPeriodStatuses.Open, reason },
                description: $"Reopened fiscal period {period.PeriodCode}: {reason}",
                cancellationToken: innerCt);

            _logger.LogInformation("Đã mở lại kỳ kế toán {Period}: {Reason}", period.PeriodCode, reason);

            return ToDto((await _sap.GetPeriodByIdAsync(periodId, innerCt))!);
        }, cancellationToken: ct);

    public async Task<IReadOnlyList<FiscalPeriodHistoryDto>> GetPeriodHistoriesAsync(
        int? fiscalPeriodId = null, CancellationToken ct = default) =>
        [.. (await _sap.GetPeriodHistoriesAsync(fiscalPeriodId, ct)).Select(h => new FiscalPeriodHistoryDto(
            h.Id, h.FiscalPeriodId, h.PeriodCode, h.Action, h.Reason,
            h.PerformedByUserId, h.PerformedByFullName, h.PerformedAt))];

    // --------------------------------------------------------------- nạp file --

    /// <summary>Nạp một file SAP, kiểm từng dòng và lưu cả dòng hỏng (spec 12.3).</summary>
    public Task<SapImportResultDto> ImportAsync(
        string fileName, Stream content, long fileSize,
        ImportSapFileRequest request, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var format = SapFileFormats.FromExtension(Path.GetExtension(fileName))
                         ?? throw new BusinessRuleException(
                             WarehouseErrors.SapUnsupportedFormat,
                             $"Unsupported file \"{fileName}\". Only .xlsx, .csv, and .txt files are accepted.");

            var period = await ResolvePeriodAsync(request.PeriodCode, innerCt);

            if (period.IsClosed)
            {
                throw new ConflictException(
                    WarehouseErrors.PeriodClosed,
                    $"Fiscal period {period.PeriodCode} is closed; additional files cannot be imported.");
            }

            var parsed = _parser.Parse(content, format);

            if (!parsed.IsValid)
            {
                // Hỏng ở mức file (sai header, rỗng) thì không có gì để lưu:
                // một lô nạp rỗng chỉ làm rác danh sách.
                throw new BusinessRuleException(parsed.ErrorCode!, parsed.ErrorMessage!);
            }

            var details = await ValidateRowsAsync(parsed.Rows, innerCt);
            var valid   = details.Count(d => d.IsValid);

            var batch = new SapImportBatch
            {
                BatchNumber      = await _sap.NextBatchNumberAsync(_clock.UtcNow, innerCt),
                FiscalPeriodId   = period.Id,
                FileName         = Truncate(fileName, 260),
                FileFormat       = format,
                FileSizeBytes    = (int)Math.Min(fileSize, int.MaxValue),
                Status           = valid == 0 ? SapImportStatuses.Rejected : SapImportStatuses.Validated,
                TotalRows        = details.Count,
                ValidRows        = valid,
                ErrorRows        = details.Count - valid,
                ImportedByUserId = _currentUser.UserId!.Value,
                ImportedAt       = _clock.UtcNow,
                Notes            = request.Notes?.Trim(),
            };

            batch.Id = await _sap.InsertBatchAsync(batch, innerCt);
            await _sap.InsertDetailsAsync(batch.Id, details, innerCt);

            await _audit.LogAsync(
                AuditActions.SapImport, AuditEntityTypes.SapImportBatch, batch.Id,
                newValue: new
                {
                    batch.BatchNumber, batch.FileName, batch.TotalRows,
                    batch.ValidRows, batch.ErrorRows, period.PeriodCode,
                },
                description: $"Imported SAP file {fileName} for period {period.PeriodCode}",
                cancellationToken: innerCt);

            _logger.LogInformation(
                "Nạp file SAP {Batch}: {Total} dòng, {Valid} hợp lệ, {Error} hỏng.",
                batch.BatchNumber, batch.TotalRows, batch.ValidRows, batch.ErrorRows);

            var saved   = (await _sap.GetBatchAsync(batch.Id, innerCt))!;
            var invalid = await _sap.GetDetailsAsync(batch.Id, onlyInvalid: true, innerCt);

            return new SapImportResultDto(ToDto(saved), [.. invalid.Select(ToDto)]);
        }, cancellationToken: ct);

    /// <summary>
    /// Kiểm từng dòng: mã vật tư có thật không, số có đọc được không.
    ///
    /// Mỗi dòng hỏng mang theo số dòng trong file và câu nói rõ hỏng ở đâu —
    /// người nạp file mở Excel ra là tìm được đúng chỗ (spec 12.3).
    /// </summary>
    private async Task<List<SapImportDetail>> ValidateRowsAsync(
        IReadOnlyList<SapRawRow> rows, CancellationToken ct)
    {
        // Tra cả danh mục một lần thay vì mỗi dòng một truy vấn: file đối
        // chiếu tháng có hàng nghìn dòng.
        var materialByCode  = await _sap.GetMaterialIdsByCodeAsync(ct);
        var warehouseByCode = await _sap.GetWarehouseIdsByCodeAsync(ct);

        var details = new List<SapImportDetail>(rows.Count);
        var seen    = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var detail = new SapImportDetail
            {
                RowNumber     = row.RowNumber,
                MaterialCode  = Truncate(row.MaterialCode?.Trim(), 32),
                WarehouseCode = Truncate(row.WarehouseCode?.Trim(), 16),
                RawLine       = row.RawLine,
                IsValid       = true,
            };

            var errors = new List<string>();

            if (row.StructureError is not null)
            {
                errors.Add(row.StructureError);
            }

            if (string.IsNullOrWhiteSpace(detail.MaterialCode))
            {
                errors.Add("missing material code");
            }
            else if (!materialByCode.TryGetValue(detail.MaterialCode, out var materialId))
            {
                errors.Add($"material code \"{detail.MaterialCode}\" does not exist in master data");
            }
            else
            {
                detail.MaterialId = materialId;

                // Trùng mã trong cùng file: hai dòng cho một vật tư thì tổng
                // nào là đúng? Từ chối dòng sau và nói rõ nó đụng dòng nào.
                if (seen.TryGetValue(detail.MaterialCode, out var firstRow))
                {
                    errors.Add($"duplicate material code (first appeared on row {firstRow})");
                }
                else
                {
                    seen[detail.MaterialCode] = row.RowNumber;
                }
            }

            if (!string.IsNullOrWhiteSpace(detail.WarehouseCode))
            {
                if (warehouseByCode.TryGetValue(detail.WarehouseCode, out var warehouseId))
                {
                    detail.WarehouseId = warehouseId;
                }
                else
                {
                    errors.Add($"warehouse code \"{detail.WarehouseCode}\" does not exist in master data");
                }
            }

            detail.QuantityIn   = ParseNumber(row.QuantityIn,   "QuantityIn",   required: true,  errors);
            detail.QuantityOut  = ParseNumber(row.QuantityOut,  "QuantityOut",  required: true,  errors);
            detail.Amount       = ParseNumber(row.Amount,       "Amount",       required: true,  errors);
            detail.AveragePrice = ParseNumber(row.AveragePrice, "AveragePrice", required: false, errors);

            if (detail.QuantityIn < 0 || detail.QuantityOut < 0)
            {
                errors.Add("quantity cannot be negative");
            }

            if (errors.Count > 0)
            {
                detail.IsValid      = false;
                detail.ErrorMessage = Truncate(
                    $"Row {row.RowNumber}: {string.Join("; ", errors)}.", 500);
            }

            details.Add(detail);
        }

        return details;
    }

    /// <summary>
    /// Đọc một ô số. Nhận cả dấu phẩy ngăn nghìn và dấu phẩy thập phân kiểu
    /// Việt Nam, vì file xuất từ SAP đi qua tay người và qua Excel trước khi
    /// tới đây.
    /// </summary>
    private static decimal? ParseNumber(
        string? raw, string column, bool required, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (required)
            {
                errors.Add($"missing {column}");
            }

            return required ? null : null;
        }

        var text = raw.Trim().Replace(" ", string.Empty);

        // "1.234,56" (kiểu Việt) và "1,234.56" (kiểu Anh) đều phải ra 1234.56.
        var lastComma = text.LastIndexOf(',');
        var lastDot   = text.LastIndexOf('.');

        if (lastComma >= 0 && lastDot >= 0)
        {
            text = lastComma > lastDot
                ? text.Replace(".", string.Empty).Replace(',', '.')
                : text.Replace(",", string.Empty);
        }
        else if (lastComma >= 0)
        {
            // Chỉ có dấu phẩy: ngăn nghìn nếu đứng cách đuôi đúng 3 chữ số.
            text = text.Length - lastComma == 4
                ? text.Replace(",", string.Empty)
                : text.Replace(',', '.');
        }

        if (decimal.TryParse(
                text, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        errors.Add($"{column} is not a valid number (\"{raw.Trim()}\")");
        return null;
    }

    // -------------------------------------------------------------- đối chiếu --

    /// <summary>
    /// Chạy một lượt đối chiếu cho lô nạp. Gọi lại sau khi điều chỉnh thì sinh
    /// lượt mới (spec 12.1 bước 8), không ghi đè lượt cũ.
    /// </summary>
    public Task<ReconciliationSummaryDto> ReconcileAsync(
        int batchId, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var batch = await RequireBatchAsync(batchId, innerCt);

            if (batch.Status == SapImportStatuses.Rejected)
            {
                throw new BusinessRuleException(
                    WarehouseErrors.SapBatchRejected,
                    $"Batch {batch.BatchNumber} has no valid rows and cannot be reconciled.");
            }

            var period = (await _sap.GetPeriodByIdAsync(batch.FiscalPeriodId, innerCt))!;

            var mms = await _sap.GetMmsTotalsAsync(period.StartDate, period.EndDate, innerCt);
            var sap = await _sap.GetDetailsAsync(batchId, onlyInvalid: false, innerCt);

            // Vật tư đã có điều chỉnh của kế toán thì lượt này đánh dấu là đã
            // xử lý, kể cả khi con số vẫn lệch: chênh lệch được giải trình chứ
            // không phải được xóa (spec 12.1 bước 7-8).
            var adjusted = (await _sap.GetAdjustedMaterialIdsAsync(batchId, innerCt)).ToHashSet();

            var runNumber = batch.LastRunNumber + 1;
            var now       = _clock.UtcNow;

            var results = Compare(batchId, runNumber, now, period, mms, sap, adjusted);

            await _sap.InsertResultsAsync(results, innerCt);
            await _sap.SetBatchRunAsync(batchId, runNumber, SapImportStatuses.Reconciled, innerCt);

            await _audit.LogAsync(
                AuditActions.SapReconcile, AuditEntityTypes.SapImportBatch, batchId,
                newValue: new
                {
                    batch.BatchNumber,
                    runNumber,
                    materials = results.Count,
                    matched   = results.Count(r => r.ResultType == ReconciliationResultTypes.Matched),
                },
                description: $"Ran SAP reconciliation for batch {batch.BatchNumber}, run #{runNumber}",
                cancellationToken: innerCt);

            _logger.LogInformation(
                "Đối chiếu SAP {Batch} lượt {Run}: {Total} vật tư, {Matched} khớp.",
                batch.BatchNumber, runNumber, results.Count,
                results.Count(r => r.ResultType == ReconciliationResultTypes.Matched));

            return await BuildSummaryAsync(batchId, runNumber, innerCt);
        }, cancellationToken: ct);

    /// <summary>
    /// So hai bộ số và phân loại từng vật tư.
    ///
    /// Thứ tự phân loại không tùy tiện: lệch số lượng được xét trước, vì nó
    /// nghĩa là hàng thật và sổ sách không khớp nhau — chuyện nặng hơn hẳn lệch
    /// tiền, và ngưỡng của nó là 0 (OQ-09). Chỉ khi số lượng đã khớp mới đi
    /// tiếp xuống tiền và giá.
    /// </summary>
    private static List<ReconciliationResult> Compare(
        int batchId, int runNumber, DateTime now, FiscalPeriod period,
        IReadOnlyList<MmsPeriodTotal> mmsTotals,
        IReadOnlyList<SapImportDetail> sapRows,
        HashSet<int> adjustedMaterialIds)
    {
        var mmsByMaterial = mmsTotals.ToDictionary(m => m.MaterialId);

        var sapByMaterial = sapRows
            .Where(r => r.IsValid && r.MaterialId is not null)
            .ToDictionary(r => r.MaterialId!.Value);

        var budgetRequired = mmsTotals.ToDictionary(m => m.MaterialId, m => m.BudgetRequired);

        var materialIds = mmsByMaterial.Keys.Union(sapByMaterial.Keys).ToList();
        var results     = new List<ReconciliationResult>(materialIds.Count);

        foreach (var materialId in materialIds)
        {
            mmsByMaterial.TryGetValue(materialId, out var mms);
            sapByMaterial.TryGetValue(materialId, out var sap);

            var mmsIn     = mms?.QuantityIn  ?? 0;
            var mmsOut    = mms?.QuantityOut ?? 0;
            var mmsAmount = mms?.Amount      ?? 0;
            var sapIn     = sap?.QuantityIn  ?? 0;
            var sapOut    = sap?.QuantityOut ?? 0;
            var sapAmount = sap?.Amount      ?? 0;

            var mmsMoved = mmsIn + mmsOut;
            var sapMoved = sapIn + sapOut;

            // Giá bình quân kỳ = giá trị luân chuyển / lượng luân chuyển. Tự
            // khớp với hai con số ngay trên nó, nên không có đường nào để một
            // dòng "khớp tiền, khớp lượng, lệch giá" tồn tại vì làm tròn.
            var mmsPrice = mmsMoved == 0 ? (decimal?)null : Round2(mmsAmount / mmsMoved);
            var sapPrice = sap?.AveragePrice
                           ?? (sapMoved == 0 ? (decimal?)null : Round2(sapAmount / sapMoved));

            // Lệch nhập và lệch xuất xét riêng. Cộng chúng lại thì một lần
            // nhập ghi nhầm thành xuất cho ra tổng 0, và dòng sai hiện lên là
            // "khớp" — đúng cái mà đối chiếu sinh ra để bắt.
            var inDiff  = mmsIn - sapIn;
            var outDiff = mmsOut - sapOut;

            // Con số đưa lên báo cáo là phần lệch lớn hơn, để người đọc nhìn
            // vào đúng chỗ thay vì một số đã bị bù trừ.
            var quantityDiff = Math.Abs(inDiff) >= Math.Abs(outDiff) ? inDiff : outDiff;
            var amountDiff   = mmsAmount - sapAmount;
            var priceDiff    = mmsPrice is null || sapPrice is null ? (decimal?)null : mmsPrice - sapPrice;

            var amountTolerance = Math.Max(
                Math.Abs(mmsAmount) * period.AmountTolerancePercent / 100m,
                period.AmountToleranceAbsolute);

            var quantityOk = Math.Abs(inDiff) <= period.QuantityTolerance
                             && Math.Abs(outDiff) <= period.QuantityTolerance;
            var amountOk   = Math.Abs(amountDiff) <= amountTolerance;

            string resultType;

            if (mms is null)
            {
                resultType = ReconciliationResultTypes.MissingInMms;
            }
            else if (sap is null)
            {
                resultType = ReconciliationResultTypes.MissingInSap;
            }
            else if (!quantityOk)
            {
                resultType = ReconciliationResultTypes.QuantityMismatch;
            }
            else if (!amountOk)
            {
                // Số lượng khớp mà tiền lệch: với vật tư có ngân sách, phần
                // chênh là tiền phòng ban đã tiêu mà MMS chưa giữ chỗ đủ — việc
                // của kế toán, không phải của kho. Phân loại riêng để đúng
                // người nhìn thấy nó (spec 12.1 bước 6-7).
                resultType = budgetRequired.GetValueOrDefault(materialId) && amountDiff < 0
                    ? ReconciliationResultTypes.BudgetDifference
                    : ReconciliationResultTypes.PriceDifference;
            }
            else
            {
                resultType = ReconciliationResultTypes.Matched;
            }

            results.Add(new ReconciliationResult
            {
                SapImportBatchId   = batchId,
                RunNumber          = runNumber,
                MaterialId         = materialId,
                MmsQuantityIn      = mmsIn,
                MmsQuantityOut     = mmsOut,
                MmsAmount          = Round2(mmsAmount),
                MmsAveragePrice    = mmsPrice,
                SapQuantityIn      = sapIn,
                SapQuantityOut     = sapOut,
                SapAmount          = Round2(sapAmount),
                SapAveragePrice    = sapPrice,
                QuantityDifference = quantityDiff,
                AmountDifference   = Round2(amountDiff),
                PriceDifference    = priceDiff,
                ResultType         = resultType,
                WithinTolerance    = quantityOk && amountOk,
                IsResolved         = adjustedMaterialIds.Contains(materialId),
                CreatedAt          = now,
            });
        }

        return [.. results.OrderBy(r => r.MaterialId)];
    }

    /// <summary>Lượt đối chiếu gần nhất của lô, hoặc một lượt cũ nếu chỉ định.</summary>
    public async Task<ReconciliationSummaryDto> GetSummaryAsync(
        int batchId, int? runNumber = null, CancellationToken ct = default)
    {
        var batch = await RequireBatchAsync(batchId, ct);
        var run   = runNumber ?? batch.LastRunNumber;

        if (run <= 0)
        {
            throw new BusinessRuleException(
                WarehouseErrors.SapNotReconciled,
                $"Batch {batch.BatchNumber} has not been reconciled yet.");
        }

        return await BuildSummaryAsync(batchId, run, ct);
    }

    private async Task<ReconciliationSummaryDto> BuildSummaryAsync(
        int batchId, int runNumber, CancellationToken ct)
    {
        var batch  = (await _sap.GetBatchAsync(batchId, ct))!;
        var rows   = await _sap.GetResultsAsync(batchId, runNumber, null, ct);
        var period = (await _sap.GetPeriodByIdAsync(batch.FiscalPeriodId, ct))!;

        var blocking = rows.Count(IsBlocking);

        return new ReconciliationSummaryDto(
            batchId, batch.BatchNumber, period.PeriodCode, period.Status,
            runNumber,
            rows.Count == 0 ? _clock.UtcNow : rows.Max(r => r.CreatedAt),
            rows.Count,
            rows.Count(r => r.ResultType == ReconciliationResultTypes.Matched),
            rows.Count(r => r.ResultType == ReconciliationResultTypes.QuantityMismatch),
            rows.Count(r => r.ResultType == ReconciliationResultTypes.PriceDifference),
            rows.Count(r => r.ResultType == ReconciliationResultTypes.BudgetDifference),
            rows.Count(r => r.ResultType == ReconciliationResultTypes.MissingInSap),
            rows.Count(r => r.ResultType == ReconciliationResultTypes.MissingInMms),
            blocking,
            !period.IsClosed && blocking == 0,
            [.. rows.Select(ToDto)]);
    }

    /// <summary>
    /// Dòng còn chặn đóng kỳ: lệch vượt ngưỡng và chưa ai xử (OQ-09).
    ///
    /// Nằm trong ngưỡng thì thôi, đã có điều chỉnh thì thôi. Hai cửa đó là tất
    /// cả — không có cửa "lệch nhỏ nên bỏ qua" nào khác.
    /// </summary>
    private static bool IsBlocking(ReconciliationResult r) =>
        ReconciliationResultTypes.NeedsAttention(r.ResultType)
        && !r.WithinTolerance
        && !r.IsResolved;

    private async Task<(int Count, IReadOnlyList<string> Codes)> CountBlockingAsync(
        FiscalPeriod period, CancellationToken ct)
    {
        var batches = await _sap.SearchBatchesAsync(
            new PagedQuery { Page = 1, PageSize = 200 }, period.Id, ct);

        var codes = new List<string>();

        foreach (var batch in batches.Items.Where(b => b.LastRunNumber > 0))
        {
            var rows = await _sap.GetResultsAsync(batch.Id, batch.LastRunNumber, null, ct);

            codes.AddRange(rows.Where(IsBlocking).Select(r => r.MaterialCode ?? $"#{r.MaterialId}"));
        }

        // Không có lô nạp nào thì cũng không có gì chặn: kỳ chưa đối chiếu vẫn
        // đóng được, và đó là lựa chọn của kế toán, không phải lỗi hệ thống.
        var distinct = codes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        return (distinct.Count, distinct);
    }

    // ------------------------------------------------------------- điều chỉnh --

    /// <summary>
    /// Kế toán điều chỉnh một dòng lệch (spec 12.1 bước 7).
    ///
    /// Cấp thêm ngân sách thì sinh bút toán ngân sách thật, đi qua đúng đường
    /// mà mọi điều chỉnh ngân sách khác đi — không có đường tắt riêng cho SAP.
    /// </summary>
    public Task<AccountingAdjustmentDto> CreateAdjustmentAsync(
        int batchId, CreateAdjustmentRequest request, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var batch  = await RequireBatchAsync(batchId, innerCt);
            var period = (await _sap.GetPeriodByIdAsync(batch.FiscalPeriodId, innerCt))!;

            if (period.IsClosed)
            {
                throw new ConflictException(
                    WarehouseErrors.PeriodClosed,
                    $"Fiscal period {period.PeriodCode} is closed; no adjustments can be posted.");
            }

            if (!AdjustmentTypes.IsKnown(request.AdjustmentType))
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed,
                    $"Unrecognized adjustment type \"{request.AdjustmentType}\".");
            }

            if (string.IsNullOrWhiteSpace(request.Reason))
            {
                throw new BusinessRuleException(
                    ErrorCodes.ReasonRequired, "Adjustment reason is required.");
            }

            if (batch.LastRunNumber <= 0)
            {
                throw new BusinessRuleException(
                    WarehouseErrors.SapNotReconciled,
                    "Please run reconciliation first before posting adjustments.");
            }

            var rows = await _sap.GetResultsAsync(batchId, batch.LastRunNumber, null, innerCt);

            var row = rows.FirstOrDefault(r => r.MaterialId == request.MaterialId)
                      ?? throw new NotFoundException(
                          "This material was not found in the latest reconciliation run.");

            var number = await _sap.NextAdjustmentNumberAsync(_clock.UtcNow, innerCt);

            if (request.AdjustmentType == AdjustmentTypes.BudgetTopUp)
            {
                if (request.DepartmentId is not > 0 || request.BudgetPeriodId is not > 0)
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        "Budget top-up requires both department and budget period.");
                }

                if (request.Amount is not > 0)
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed, "Top-up amount must be greater than 0.");
                }
            }

            var adjustment = new AccountingAdjustment
            {
                AdjustmentNumber       = number,
                SapImportBatchId       = batchId,
                ReconciliationResultId = row.Id,
                MaterialId             = request.MaterialId,
                DepartmentId           = request.DepartmentId,
                AdjustmentType         = request.AdjustmentType,
                Amount                 = request.Amount,
                Reason                 = request.Reason.Trim(),
                CreatedByUserId        = _currentUser.UserId!.Value,
                CreatedByUserName      = _currentUser.UserName,
                CreatedAt              = _clock.UtcNow,
            };

            adjustment.Id = await _sap.InsertAdjustmentAsync(adjustment, innerCt);

            // Ngân sách thuộc Requisition. BudgetTransactionId điền vào khi có trả
            // lời; nếu bị từ chối thì dòng này trở lại "chưa xử lý" kèm lý do.
            if (adjustment.AdjustmentType == AdjustmentTypes.BudgetTopUp)
            {
                await _outbox.EnqueueAsync(new BudgetTopUpApproved(
                    adjustment.Id, number, request.DepartmentId!.Value, request.BudgetPeriodId!.Value, request.Amount!.Value,
                    $"SAP reconciliation {batch.BatchNumber}: {request.Reason.Trim()}",
                    new EventActor(_currentUser.UserId, _currentUser.UserName)), innerCt);
            }

            // Đánh dấu ngay trên lượt hiện tại, để màn hình thấy kết quả mà
            // không cần chạy lại. Chạy lại vẫn nên làm, và sẽ dựng lại cờ này
            // từ bảng điều chỉnh.
            await _sap.MarkResolvedAsync(batchId, batch.LastRunNumber, request.MaterialId, innerCt);

            await _audit.LogAsync(
                AuditActions.SapAdjust, AuditEntityTypes.SapImportBatch, batchId,
                newValue: new
                {
                    adjustment.AdjustmentNumber, adjustment.AdjustmentType,
                    adjustment.Amount, materialCode = row.MaterialCode,
                },
                description: $"Posted adjustment {number} for {row.MaterialCode}: {adjustment.Reason}",
                cancellationToken: innerCt);

            var saved = await _sap.GetAdjustmentsAsync(batchId, innerCt);

            return ToDto(saved.First(a => a.Id == adjustment.Id));
        }, cancellationToken: ct);

    public async Task<IReadOnlyList<AccountingAdjustmentDto>> GetAdjustmentsAsync(
        int batchId, CancellationToken ct = default) =>
        [.. (await _sap.GetAdjustmentsAsync(batchId, ct)).Select(ToDto)];

    // ------------------------------------------------------------ truy vấn lô --

    public async Task<PagedResult<SapImportBatchDto>> SearchBatchesAsync(
        PagedQuery query, int? fiscalPeriodId, CancellationToken ct = default) =>
        (await _sap.SearchBatchesAsync(query, fiscalPeriodId, ct)).Map(ToDto);

    public async Task<SapImportResultDto> GetBatchAsync(int batchId, CancellationToken ct = default)
    {
        var batch   = await RequireBatchAsync(batchId, ct);
        var invalid = await _sap.GetDetailsAsync(batchId, onlyInvalid: true, ct);

        return new SapImportResultDto(ToDto(batch), [.. invalid.Select(ToDto)]);
    }

    public async Task<IReadOnlyList<SapImportDetailDto>> GetBatchRowsAsync(
        int batchId, bool? onlyInvalid, CancellationToken ct = default) =>
        [.. (await _sap.GetDetailsAsync(batchId, onlyInvalid, ct)).Select(ToDto)];

    /// <summary>Số liệu MMS của lượt gần nhất, dạng file để PM tải lên SAP (spec 12.1 bước 10).</summary>
    public async Task<(string FileName, byte[] Content)> ExportAsync(
        int batchId, CancellationToken ct = default)
    {
        var batch = await RequireBatchAsync(batchId, ct);

        if (batch.LastRunNumber <= 0)
        {
            throw new BusinessRuleException(
                WarehouseErrors.SapNotReconciled,
                $"Batch {batch.BatchNumber} has not been reconciled yet; nothing to export.");
        }

        var rows = await _sap.GetResultsAsync(batchId, batch.LastRunNumber, null, ct);

        await _audit.LogAsync(
            AuditActions.SapExport, AuditEntityTypes.SapImportBatch, batchId,
            newValue: new { batch.BatchNumber, rows = rows.Count },
            description: $"Exported SAP reconciliation file for batch {batch.BatchNumber}",
            cancellationToken: ct);

        return ($"{batch.BatchNumber}-export.csv", BuildExportCsv(rows));
    }

    /// <summary>
    /// Xuất đúng mẫu đã nhận vào (<see cref="SapFileTemplate.Columns"/>): file
    /// ra khỏi hệ thống rồi quay lại được mà không phải đổi gì.
    ///
    /// CSV chứ không phải xlsx, và có BOM: người nhận mở bằng Excel trên máy
    /// Windows tiếng Việt, không có BOM thì tên vật tư ra một dãy ký tự lạ.
    /// </summary>
    private static byte[] BuildExportCsv(IReadOnlyList<ReconciliationResult> rows)
    {
        var text = new System.Text.StringBuilder();

        text.AppendLine(string.Join(",", SapFileTemplate.Columns));

        foreach (var row in rows)
        {
            text.AppendLine(string.Join(",", new[]
            {
                Csv(row.MaterialCode),
                Csv(row.MaterialName),
                Csv(string.Empty),
                Num(row.MmsQuantityIn),
                Num(row.MmsQuantityOut),
                Num(row.MmsAmount),
                Num(row.MmsAveragePrice ?? 0),
            }));
        }

        return System.Text.Encoding.UTF8.GetPreamble()
            .Concat(System.Text.Encoding.UTF8.GetBytes(text.ToString()))
            .ToArray();
    }

    private static string Csv(string? value)
    {
        var text = value ?? string.Empty;

        return text.Contains(',') || text.Contains('"')
            ? $"\"{text.Replace("\"", "\"\"")}\""
            : text;
    }

    private static string Num(decimal value) =>
        value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private async Task<SapImportBatch> RequireBatchAsync(int batchId, CancellationToken ct) =>
        await _sap.GetBatchAsync(batchId, ct)
        ?? throw new NotFoundException("SAP import batch not found.");

    private const decimal DefaultQuantityTolerance       = 0m;
    private const decimal DefaultAmountTolerancePercent  = 0.5m;
    private const decimal DefaultAmountToleranceAbsolute = 10_000m;

    private async Task<FiscalPeriod> ResolvePeriodAsync(string? periodCode, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(periodCode))
        {
            return await _sap.GetPeriodByCodeAsync(periodCode.Trim(), ct)
                   ?? throw new NotFoundException(
                       WarehouseErrors.PeriodNotFound, $"Fiscal period {periodCode} not found.");
        }

        var today = DateOnly.FromDateTime(_clock.UtcNow);

        return await _sap.GetPeriodByDateAsync(today, ct)
               ?? throw new BusinessRuleException(
                   WarehouseErrors.PeriodNotFound,
                   $"No fiscal period is open for {today:dd/MM/yyyy}. Please open a period before importing.");
    }

    private static string Truncate(string? value, int max) =>
        value is null ? string.Empty : value.Length <= max ? value : value[..max];

    // ------------------------------------------------------------- chuyển DTO --

    private static FiscalPeriodDto ToDto(FiscalPeriod p) => new(
        p.Id, p.PeriodCode, p.Year, p.Month, p.StartDate, p.EndDate,
        p.Status, FiscalPeriodStatuses.Label(p.Status),
        p.QuantityTolerance, p.AmountTolerancePercent, p.AmountToleranceAbsolute,
        p.ClosedAt, p.ClosedByFullName, p.CloseNote,
        p.ReopenedAt, p.ReopenedByFullName, p.ReopenReason);

    private static SapImportBatchDto ToDto(SapImportBatch b) => new(
        b.Id, b.BatchNumber, b.FiscalPeriodId, b.PeriodCode ?? string.Empty,
        b.PeriodStatus ?? string.Empty, b.FileName, b.FileFormat, b.FileSizeBytes,
        b.Status, SapImportStatuses.Label(b.Status),
        b.TotalRows, b.ValidRows, b.ErrorRows, b.LastRunNumber,
        b.ImportedByFullName ?? string.Empty, b.ImportedAt, b.Notes);

    private static SapImportDetailDto ToDto(SapImportDetail d) => new(
        d.Id, d.RowNumber, d.MaterialCode, d.MaterialName, d.WarehouseCode,
        d.QuantityIn, d.QuantityOut, d.Amount, d.AveragePrice,
        d.IsValid, d.ErrorMessage, d.RawLine);

    private static ReconciliationRowDto ToDto(ReconciliationResult r) => new(
        r.Id, r.MaterialId, r.MaterialCode ?? string.Empty, r.MaterialName ?? string.Empty, r.UomCode,
        r.MmsQuantityIn, r.MmsQuantityOut, r.MmsAmount, r.MmsAveragePrice,
        r.SapQuantityIn, r.SapQuantityOut, r.SapAmount, r.SapAveragePrice,
        r.QuantityDifference, r.AmountDifference, r.PriceDifference,
        r.ResultType, ReconciliationResultTypes.Label(r.ResultType),
        r.WithinTolerance, r.IsResolved);

    private static AccountingAdjustmentDto ToDto(AccountingAdjustment a) => new(
        a.Id, a.AdjustmentNumber, a.MaterialId,
        a.MaterialCode ?? string.Empty, a.MaterialName ?? string.Empty,
        a.DepartmentCode, a.AdjustmentType, AdjustmentTypes.Label(a.AdjustmentType),
        a.Amount, a.Reason, a.BudgetTransactionId,
        a.CreatedByFullName ?? string.Empty, a.CreatedAt);
}
