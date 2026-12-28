using System.Data;
using Dapper;

namespace MMS.Warehouse.Features.Sap;

public sealed class SapRepository : ISapRepository
{
    private readonly IUnitOfWork _uow;

    public SapRepository(IUnitOfWork uow) => _uow = uow;

    // ------------------------------------------------------------- kỳ kế toán --

    public async Task<IReadOnlyList<FiscalPeriod>> GetPeriodsAsync(CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<FiscalPeriod>("dbo.usp_Sap_GetPeriods", cancellationToken: ct)];

    public Task<FiscalPeriod?> GetPeriodByIdAsync(int periodId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<FiscalPeriod>(
            "dbo.usp_Sap_GetPeriodById", new { PeriodId = periodId }, ct);

    public Task<FiscalPeriod?> GetPeriodByCodeAsync(string periodCode, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<FiscalPeriod>(
            "dbo.usp_Sap_GetPeriodByCode", new { PeriodCode = periodCode }, ct);

    public Task<FiscalPeriod?> GetPeriodByDateAsync(DateOnly onDate, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<FiscalPeriod>(
            "dbo.usp_Sap_GetPeriodByDate", new { OnDate = onDate }, ct);

    public Task<int> InsertPeriodAsync(FiscalPeriod period, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Sap_InsertPeriod",
            new
            {
                period.PeriodCode,
                period.Year,
                period.Month,
                period.StartDate,
                period.EndDate,
                period.Status,
                period.QuantityTolerance,
                period.AmountTolerancePercent,
                period.AmountToleranceAbsolute
            }, ct);

    public Task<int> ClosePeriodAsync(
        int periodId, int userId, string? note, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Sap_ClosePeriod",
            new { PeriodId = periodId, UserId = userId, Note = note, Now = now }, ct);

    public Task<int> ReopenPeriodAsync(
        int periodId, int userId, string reason, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Sap_ReopenPeriod",
            new { PeriodId = periodId, UserId = userId, Reason = reason, Now = now }, ct);

    public async Task<IReadOnlyList<FiscalPeriodHistory>> GetPeriodHistoriesAsync(
        int? fiscalPeriodId = null, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<FiscalPeriodHistory>(
            "dbo.usp_Sap_GetPeriodHistories", new { FiscalPeriodId = fiscalPeriodId }, ct)];

    // ----------------------------------------------------------------- lô nạp --

    public async Task<string> NextBatchNumberAsync(DateTime now, CancellationToken ct = default)
    {
        const string prefix = "SAP";
        var periodKey = now.ToString("yyyyMM");

        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D4}";
    }

    public Task<int> InsertBatchAsync(SapImportBatch batch, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Sap_InsertBatch",
            new
            {
                batch.BatchNumber,
                batch.FiscalPeriodId,
                batch.FileName,
                batch.FileFormat,
                batch.FileSizeBytes,
                batch.Status,
                batch.TotalRows,
                batch.ValidRows,
                batch.ErrorRows,
                batch.ImportedByUserId,
                batch.ImportedAt,
                batch.Notes
            }, ct);

    public Task<SapImportBatch?> GetBatchAsync(int batchId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<SapImportBatch>(
            "dbo.usp_Sap_GetBatch", new { BatchId = batchId }, ct);

    public async Task<PagedResult<SapImportBatch>> SearchBatchesAsync(
        PagedQuery query, int? fiscalPeriodId, CancellationToken ct = default)
    {
        var parameters = new
        {
            FiscalPeriodId = fiscalPeriodId,
            Search         = query.Search,
            SortBy         = query.SortBy,
            Offset         = query.Offset,
            PageSize       = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Sap_SearchBatches", parameters, ct);

        var total = await grid.ReadSingleAsync<int>();
        var rows  = (await grid.ReadAsync<SapImportBatch>()).ToList();

        return new PagedResult<SapImportBatch>(rows, query.Page, query.PageSize, total);
    }

    public Task<int> SetBatchRunAsync(
        int batchId, int runNumber, string status, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Sap_SetBatchRun",
            new { BatchId = batchId, RunNumber = runNumber, Status = status }, ct);

    // ------------------------------------------------- tra danh mục khi kiểm --

    public async Task<IReadOnlyDictionary<string, int>> GetMaterialIdsByCodeAsync(
        CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<(string MaterialCode, int Id)>(
            "dbo.usp_Sap_GetMaterialIdsByCode", cancellationToken: ct);

        return rows.ToDictionary(r => r.MaterialCode, r => r.Id, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyDictionary<string, int>> GetWarehouseIdsByCodeAsync(
        CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<(string Code, int Id)>(
            "dbo.usp_Sap_GetWarehouseIdsByCode", cancellationToken: ct);

        return rows.ToDictionary(r => r.Code, r => r.Id, StringComparer.OrdinalIgnoreCase);
    }

    // --------------------------------------------------------------- dòng file --

    public async Task InsertDetailsAsync(
        int batchId, IReadOnlyList<SapImportDetail> details, CancellationToken ct = default)
    {
        if (details.Count == 0)
        {
            return;
        }

        var table = new DataTable();
        table.Columns.Add("RowNumber",     typeof(int));
        table.Columns.Add("MaterialCode",  typeof(string));
        table.Columns.Add("MaterialId",    typeof(int));
        table.Columns.Add("WarehouseCode", typeof(string));
        table.Columns.Add("WarehouseId",   typeof(int));
        table.Columns.Add("QuantityIn",    typeof(decimal));
        table.Columns.Add("QuantityOut",   typeof(decimal));
        table.Columns.Add("Amount",        typeof(decimal));
        table.Columns.Add("AveragePrice",  typeof(decimal));
        table.Columns.Add("IsValid",       typeof(bool));
        table.Columns.Add("ErrorMessage",  typeof(string));
        table.Columns.Add("RawLine",       typeof(string));

        foreach (var d in details)
        {
            d.SapImportBatchId = batchId;
            table.Rows.Add(
                d.RowNumber,
                (object?)d.MaterialCode  ?? DBNull.Value,
                (object?)d.MaterialId    ?? DBNull.Value,
                (object?)d.WarehouseCode ?? DBNull.Value,
                (object?)d.WarehouseId   ?? DBNull.Value,
                (object?)d.QuantityIn    ?? DBNull.Value,
                (object?)d.QuantityOut   ?? DBNull.Value,
                (object?)d.Amount        ?? DBNull.Value,
                (object?)d.AveragePrice  ?? DBNull.Value,
                d.IsValid,
                (object?)d.ErrorMessage  ?? DBNull.Value,
                (object?)d.RawLine       ?? DBNull.Value);
        }

        await _uow.ExecuteSpAsync(
            "dbo.usp_Sap_InsertDetails",
            new
            {
                BatchId = batchId,
                Rows    = table.AsTableValuedParameter("dbo.SapImportDetailList")
            }, ct);
    }

    public async Task<IReadOnlyList<SapImportDetail>> GetDetailsAsync(
        int batchId, bool? onlyInvalid, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<SapImportDetail>(
            "dbo.usp_Sap_GetDetails",
            new { BatchId = batchId, OnlyInvalid = onlyInvalid }, ct)];

    // ---------------------------------------------------------------- đối chiếu --

    public async Task<IReadOnlyList<MmsPeriodTotal>> GetMmsTotalsAsync(
        DateOnly startDate, DateOnly endDate, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<MmsPeriodTotal>(
            "dbo.usp_Sap_GetMmsTotals",
            new { StartDate = startDate, EndDate = endDate }, ct)];

    public async Task InsertResultsAsync(
        IReadOnlyList<ReconciliationResult> results, CancellationToken ct = default)
    {
        if (results.Count == 0)
        {
            return;
        }

        var table = new DataTable();
        table.Columns.Add("SapImportBatchId",   typeof(int));
        table.Columns.Add("RunNumber",          typeof(int));
        table.Columns.Add("MaterialId",         typeof(int));
        table.Columns.Add("MmsQuantityIn",      typeof(decimal));
        table.Columns.Add("MmsQuantityOut",     typeof(decimal));
        table.Columns.Add("MmsAmount",          typeof(decimal));
        table.Columns.Add("MmsAveragePrice",    typeof(decimal));
        table.Columns.Add("SapQuantityIn",      typeof(decimal));
        table.Columns.Add("SapQuantityOut",     typeof(decimal));
        table.Columns.Add("SapAmount",          typeof(decimal));
        table.Columns.Add("SapAveragePrice",    typeof(decimal));
        table.Columns.Add("QuantityDifference", typeof(decimal));
        table.Columns.Add("AmountDifference",   typeof(decimal));
        table.Columns.Add("PriceDifference",    typeof(decimal));
        table.Columns.Add("ResultType",         typeof(string));
        table.Columns.Add("WithinTolerance",    typeof(bool));
        table.Columns.Add("IsResolved",         typeof(bool));
        table.Columns.Add("CreatedAt",          typeof(DateTime));

        foreach (var r in results)
        {
            table.Rows.Add(
                r.SapImportBatchId,
                r.RunNumber,
                r.MaterialId,
                r.MmsQuantityIn,
                r.MmsQuantityOut,
                r.MmsAmount,
                (object?)r.MmsAveragePrice ?? DBNull.Value,
                r.SapQuantityIn,
                r.SapQuantityOut,
                r.SapAmount,
                (object?)r.SapAveragePrice ?? DBNull.Value,
                r.QuantityDifference,
                r.AmountDifference,
                (object?)r.PriceDifference ?? DBNull.Value,
                r.ResultType,
                r.WithinTolerance,
                r.IsResolved,
                r.CreatedAt);
        }

        await _uow.ExecuteSpAsync(
            "dbo.usp_Sap_InsertResults",
            new { Rows = table.AsTableValuedParameter("dbo.ReconciliationResultList") }, ct);
    }

    public async Task<IReadOnlyList<ReconciliationResult>> GetResultsAsync(
        int batchId, int runNumber, string? resultType, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<ReconciliationResult>(
            "dbo.usp_Sap_GetResults",
            new { BatchId = batchId, RunNumber = runNumber, ResultType = resultType }, ct)];

    public Task<int> MarkResolvedAsync(
        int batchId, int runNumber, int materialId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Sap_MarkResolved",
            new { BatchId = batchId, RunNumber = runNumber, MaterialId = materialId }, ct);

    // --------------------------------------------------------------- điều chỉnh --

    public async Task<string> NextAdjustmentNumberAsync(DateTime now, CancellationToken ct = default)
    {
        const string prefix = "ADJ";
        var periodKey = now.ToString("yyyyMM");

        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D4}";
    }

    public Task<int> InsertAdjustmentAsync(
        AccountingAdjustment adjustment, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Sap_InsertAdjustment",
            new
            {
                adjustment.AdjustmentNumber,
                adjustment.SapImportBatchId,
                adjustment.ReconciliationResultId,
                adjustment.MaterialId,
                adjustment.DepartmentId,
                adjustment.AdjustmentType,
                adjustment.Amount,
                adjustment.Reason,
                adjustment.BudgetTransactionId,
                adjustment.CreatedByUserId,
                adjustment.CreatedByUserName,
                adjustment.CreatedAt
            }, ct);

    public async Task<IReadOnlyList<AccountingAdjustment>> GetAdjustmentsAsync(
        int batchId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<AccountingAdjustment>(
            "dbo.usp_Sap_GetAdjustments", new { BatchId = batchId }, ct)];

    public async Task<IReadOnlyList<int>> GetAdjustedMaterialIdsAsync(
        int batchId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<int>(
            "dbo.usp_Sap_GetAdjustedMaterialIds", new { BatchId = batchId }, ct)];
}
