namespace MMS.Requisition.Features.Budgets;

public sealed class BudgetRepository : IBudgetRepository
{
    private readonly IUnitOfWork _uow;

    public BudgetRepository(IUnitOfWork uow) => _uow = uow;

    public Task<BudgetPeriod?> GetOpenPeriodAsync(DateOnly onDate, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<BudgetPeriod>(
            "dbo.usp_Budgets_GetOpenPeriod", new { OnDate = onDate }, ct);

    public Task<BudgetPeriod?> GetPeriodByIdAsync(int periodId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<BudgetPeriod>(
            "dbo.usp_Budgets_GetPeriodById", new { PeriodId = periodId }, ct);

    public async Task<IReadOnlyList<BudgetPeriod>> GetPeriodsAsync(CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<BudgetPeriod>(
            "dbo.usp_Budgets_GetPeriods", cancellationToken: ct)).ToList();

    public async Task<IReadOnlyList<BudgetPeriod>> GetPeriodsForUpdateAsync(CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<BudgetPeriod>(
            "dbo.usp_Budgets_GetPeriodsForUpdate", cancellationToken: ct)).ToList();

    public Task<int> InsertPeriodAsync(BudgetPeriod period, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Budgets_InsertPeriod",
            new { period.Code, period.Name, period.StartDate, period.EndDate }, ct);

    public Task<int> InsertAllocationAsync(
        int departmentId, int periodId, decimal amount, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Budgets_InsertAllocation",
            new { DepartmentId = departmentId, PeriodId = periodId, BudgetAmount = amount }, ct);

    public async Task<PagedResult<DepartmentBudget>> SearchAsync(
        PagedQuery query, int? periodId, int? departmentId, CancellationToken ct = default)
    {
        var parameters = new
        {
            PeriodId     = periodId,
            DepartmentId = departmentId,
            Search       = query.Search,
            SortBy       = query.SortBy,
            SortDesc     = query.SortDescending,
            Offset       = query.Offset,
            PageSize     = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Budgets_Search", parameters, ct);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<DepartmentBudget>()).ToList();

        return new PagedResult<DepartmentBudget>(items, query.Page, query.PageSize, total);
    }

    public Task<DepartmentBudget?> GetAsync(int departmentId, int periodId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<DepartmentBudget>(
            "dbo.usp_Budgets_Get",
            new { DepartmentId = departmentId, PeriodId = periodId }, ct);

    public Task<DepartmentBudget?> GetForUpdateAsync(
        int departmentId, int periodId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<DepartmentBudget>(
            "dbo.usp_Budgets_GetForUpdate",
            new { DepartmentId = departmentId, PeriodId = periodId }, ct);

    public Task<int> ApplyAmountsAsync(
        int departmentBudgetId,
        decimal reservedDelta,
        decimal usedDelta,
        decimal refundedDelta,
        decimal adjustedDelta,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Budgets_ApplyAmounts",
            new
            {
                DepartmentBudgetId = departmentBudgetId,
                ReservedDelta      = reservedDelta,
                UsedDelta          = usedDelta,
                RefundedDelta      = refundedDelta,
                AdjustedDelta      = adjustedDelta
            }, ct);

    public Task<long> InsertTransactionAsync(BudgetTransaction transaction, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<long>(
            "dbo.usp_Budgets_InsertTransaction",
            new
            {
                transaction.DepartmentBudgetId,
                transaction.TransactionType,
                transaction.Amount,
                transaction.IssueRequestId,
                transaction.ReferenceNo,
                transaction.Reason,
                transaction.BalanceAfter,
                transaction.CreatedByUserId,
                transaction.CreatedByUserName,
                transaction.CreatedAt
            }, ct);

    public async Task<bool> HasTransactionAsync(
        int issueRequestId, string transactionType, CancellationToken ct = default) =>
        await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Budgets_HasTransaction",
            new { IssueRequestId = issueRequestId, TransactionType = transactionType }, ct) > 0;

    public async Task<PagedResult<BudgetTransaction>> SearchTransactionsAsync(
        PagedQuery query, int departmentBudgetId, string? transactionType, CancellationToken ct = default)
    {
        var parameters = new
        {
            DepartmentBudgetId = departmentBudgetId,
            TransactionType    = transactionType,
            Offset             = query.Offset,
            PageSize           = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Budgets_SearchTransactions", parameters, ct);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<BudgetTransaction>()).ToList();

        return new PagedResult<BudgetTransaction>(items, query.Page, query.PageSize, total);
    }

    public async Task<IReadOnlyList<BudgetReconciliationRow>> ReconcileAsync(
        int? periodId, int? departmentId = null, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<BudgetReconciliationRow>(
            "dbo.usp_Budgets_Reconcile",
            new { PeriodId = periodId, DepartmentId = departmentId }, ct)).ToList();

    public async Task<IReadOnlyList<MonthlyBudgetCheckRow>> GetMonthlyCheckAsync(
        string yearMonth, int? departmentId, string? search, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<MonthlyBudgetCheckRow>(
            "dbo.usp_Budget_GetMonthlyCheck",
            new { YearMonth = yearMonth, DepartmentId = departmentId, Search = search }, ct)).ToList();

    public async Task<IReadOnlyList<WbsUsageTraceRow>> GetWbsUsageTraceAsync(
        string? yearMonth,
        int? departmentId,
        string? costCenterCode,
        string? wbsCode,
        string? requestNumber,
        string? material,
        CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<WbsUsageTraceRow>(
            "dbo.usp_Budget_GetWbsUsageTrace",
            new
            {
                YearMonth      = yearMonth,
                DepartmentId   = departmentId,
                CostCenterCode = costCenterCode,
                WbsCode        = wbsCode,
                RequestNumber  = requestNumber,
                Material       = material,
            }, ct)).ToList();

    public async Task<IReadOnlyList<CostCenterRow>> GetCostCentersAsync(
        int? departmentId, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<CostCenterRow>(
            "dbo.usp_Budget_GetCostCenters",
            new { DepartmentId = departmentId }, ct)).ToList();

    public async Task<IReadOnlyList<WbsCodeRow>> GetWbsCodesAsync(
        int? departmentId, int? costCenterId, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<WbsCodeRow>(
            "dbo.usp_Budget_GetWbsCodes",
            new { DepartmentId = departmentId, CostCenterId = costCenterId }, ct)).ToList();

    public Task<int> CreateWbsCodeAsync(
        string code,
        string name,
        string category,
        int costCenterId,
        int departmentId,
        decimal monthlyBudget,
        string contactName,
        string contactEmail,
        string? contactPhone,
        DateOnly validFrom,
        DateOnly validTo,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Budget_CreateWbsCode",
            new
            {
                Code          = code,
                Name          = name,
                Category      = category,
                CostCenterId  = costCenterId,
                DepartmentId  = departmentId,
                MonthlyBudget = monthlyBudget,
                ContactName   = contactName,
                ContactEmail  = contactEmail,
                ContactPhone  = contactPhone,
                ValidFrom     = validFrom.ToDateTime(TimeOnly.MinValue),
                ValidTo       = validTo.ToDateTime(TimeOnly.MinValue),
            }, ct);

    public Task<int> CreateTopUpRequestAsync(
        string yearMonth,
        int departmentId,
        int? costCenterId,
        int? wbsCodeId,
        decimal requestedAmount,
        string reason,
        string contactName,
        string contactEmail,
        int requestedByUserId,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Budget_CreateTopUpRequest",
            new
            {
                YearMonth         = yearMonth,
                DepartmentId      = departmentId,
                CostCenterId      = costCenterId,
                WbsCodeId         = wbsCodeId,
                RequestedAmount   = requestedAmount,
                Reason            = reason,
                ContactName       = contactName,
                ContactEmail      = contactEmail,
                RequestedByUserId = requestedByUserId,
            }, ct);

    public Task SetIssueRequestCostTrackingAsync(
        int issueRequestId, int? costCenterId, int? wbsCodeId, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync(
            "dbo.usp_IssueRequests_SetCostTracking",
            new { Id = issueRequestId, CostCenterId = costCenterId, WbsCodeId = wbsCodeId }, ct);

    public Task<IssueRequestCostTrackingRow?> GetIssueRequestCostTrackingAsync(
        int issueRequestId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<IssueRequestCostTrackingRow>(
            "dbo.usp_IssueRequests_GetCostTracking",
            new { Id = issueRequestId }, ct);
}
