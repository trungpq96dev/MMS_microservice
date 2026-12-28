namespace MMS.Warehouse.Features.Sap;

/// <summary>Kỳ kế toán, lô nạp SAP, kết quả đối chiếu và điều chỉnh (spec 12).</summary>
public interface ISapRepository
{
    // --- kỳ kế toán ---

    Task<IReadOnlyList<FiscalPeriod>> GetPeriodsAsync(CancellationToken ct = default);

    Task<FiscalPeriod?> GetPeriodByIdAsync(int periodId, CancellationToken ct = default);

    Task<FiscalPeriod?> GetPeriodByCodeAsync(string periodCode, CancellationToken ct = default);

    /// <summary>Kỳ chứa ngày này, bất kể mở hay đóng.</summary>
    Task<FiscalPeriod?> GetPeriodByDateAsync(DateOnly onDate, CancellationToken ct = default);

    Task<int> InsertPeriodAsync(FiscalPeriod period, CancellationToken ct = default);

    /// <summary>
    /// Đóng kỳ bằng UPDATE có điều kiện Status = 'Open'. Trả 0 nghĩa là ai đó
    /// vừa đóng trước — chống đóng hai lần mà không cần khóa.
    /// </summary>
    Task<int> ClosePeriodAsync(
        int periodId, int userId, string? note, DateTime now, CancellationToken ct = default);

    Task<int> ReopenPeriodAsync(
        int periodId, int userId, string reason, DateTime now, CancellationToken ct = default);

    Task<IReadOnlyList<FiscalPeriodHistory>> GetPeriodHistoriesAsync(
        int? fiscalPeriodId = null, CancellationToken ct = default);

    // --- lô nạp ---

    Task<string> NextBatchNumberAsync(DateTime now, CancellationToken ct = default);

    Task<int> InsertBatchAsync(SapImportBatch batch, CancellationToken ct = default);

    Task<SapImportBatch?> GetBatchAsync(int batchId, CancellationToken ct = default);

    Task<PagedResult<SapImportBatch>> SearchBatchesAsync(
        PagedQuery query, int? fiscalPeriodId, CancellationToken ct = default);

    Task<int> SetBatchRunAsync(
        int batchId, int runNumber, string status, CancellationToken ct = default);

    // --- tra danh mục khi kiểm file ---

    /// <summary>Mã vật tư -> Id, cho một lần tra cả file thay vì mỗi dòng một truy vấn.</summary>
    Task<IReadOnlyDictionary<string, int>> GetMaterialIdsByCodeAsync(CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, int>> GetWarehouseIdsByCodeAsync(CancellationToken ct = default);

    // --- dòng file ---

    Task InsertDetailsAsync(
        int batchId, IReadOnlyList<SapImportDetail> details, CancellationToken ct = default);

    Task<IReadOnlyList<SapImportDetail>> GetDetailsAsync(
        int batchId, bool? onlyInvalid, CancellationToken ct = default);

    // --- đối chiếu ---

    /// <summary>Gom sổ cái kho của một kỳ theo vật tư (spec 12.1 bước 2).</summary>
    Task<IReadOnlyList<MmsPeriodTotal>> GetMmsTotalsAsync(
        DateOnly startDate, DateOnly endDate, CancellationToken ct = default);

    Task InsertResultsAsync(
        IReadOnlyList<ReconciliationResult> results, CancellationToken ct = default);

    Task<IReadOnlyList<ReconciliationResult>> GetResultsAsync(
        int batchId, int runNumber, string? resultType, CancellationToken ct = default);

    Task<int> MarkResolvedAsync(
        int batchId, int runNumber, int materialId, CancellationToken ct = default);

    // --- điều chỉnh ---

    Task<string> NextAdjustmentNumberAsync(DateTime now, CancellationToken ct = default);

    Task<int> InsertAdjustmentAsync(AccountingAdjustment adjustment, CancellationToken ct = default);

    Task<IReadOnlyList<AccountingAdjustment>> GetAdjustmentsAsync(
        int batchId, CancellationToken ct = default);

    /// <summary>Vật tư đã có điều chỉnh trong lô này; đóng kỳ nhìn vào đây.</summary>
    Task<IReadOnlyList<int>> GetAdjustedMaterialIdsAsync(int batchId, CancellationToken ct = default);
}
