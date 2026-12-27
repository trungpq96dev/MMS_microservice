namespace MMS.Requisition;

public sealed class IssueRequestRepository : IIssueRequestRepository
{
    private readonly IUnitOfWork _uow;

    public IssueRequestRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<IssueRequest>> SearchAsync(
        PagedQuery query, IssueRequestFilter filter, CancellationToken ct = default)
    {
        var parameters = new
        {
            ApprovalStatus          = filter.ApprovalStatus,
            FulfillmentStatus       = filter.FulfillmentStatus,
            DepartmentId            = filter.DepartmentId,
            WarehouseId             = filter.WarehouseId,
            RequesterUserId         = filter.RequesterUserId,
            ViewerUserId            = filter.ViewerUserId,
            ApproverLeaderUserId    = filter.ApproverLeaderUserId,
            PendingStatus           = PendingStatusFor(filter.PendingForLevel),
            AllowedApprovalStatuses = filter.AllowedApprovalStatuses is null
                ? null
                : string.Join(',', filter.AllowedApprovalStatuses),
            FromDate                = filter.FromDate,
            ToDate                  = filter.ToDate,
            RequestNumber           = filter.RequestNumber,
            Requester               = filter.Requester,
            Material                = filter.Material,
            SortBy                  = query.SortBy,
            SortDesc                = query.SortDescending,
            Offset                  = query.Offset,
            PageSize                = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_IssueRequests_Search", parameters, ct);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<IssueRequest>()).ToList();

        return new PagedResult<IssueRequest>(items, query.Page, query.PageSize, total);
    }

    private static string? PendingStatusFor(string? level) => level switch
    {
        ApprovalLevels.Leader => ApprovalStatuses.Submitted,
        ApprovalLevels.Gps    => ApprovalStatuses.LeaderApproved,
        _                     => null,
    };

    public Task<IssueRequest?> GetByNumberAsync(string requestNumber, CancellationToken ct = default) =>
        LoadFullAsync("dbo.usp_IssueRequests_GetByNumber", new { RequestNumber = requestNumber }, ct);

    public Task<IssueRequest?> GetByIdAsync(int id, CancellationToken ct = default) =>
        LoadFullAsync("dbo.usp_IssueRequests_GetById", new { Id = id }, ct);

    private async Task<IssueRequest?> LoadFullAsync(
        string storedProcedure, object parameters, CancellationToken ct)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(storedProcedure, parameters, ct);

        var request = await grid.ReadFirstOrDefaultAsync<IssueRequest>();

        if (request is null)
        {
            return null;
        }

        request.Details   = (await grid.ReadAsync<IssueRequestDetail>()).ToList();
        request.Approvals = (await grid.ReadAsync<IssueApproval>()).ToList();

        return request;
    }

    public Task<IssueRequest?> GetForUpdateAsync(int id, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<IssueRequest>(
            "dbo.usp_IssueRequests_GetForUpdate", new { Id = id }, ct);

    public async Task<IReadOnlyList<IssueRequestDetail>> GetDetailsAsync(
        int requestId, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<IssueRequestDetail>(
            "dbo.usp_IssueRequests_GetDetails", new { RequestId = requestId }, ct)).ToList();

    public Task<int> InsertAsync(IssueRequest request, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_Insert",
            new
            {
                request.RequestNumber,
                request.RequesterUserId,
                request.DepartmentId,
                request.WarehouseId,
                request.BudgetPeriodId,
                request.RequestDate,
                request.RequiredDate,
                request.Purpose,
                request.Notes,
                request.ApprovalStatus,
                request.FulfillmentStatus,
                request.TotalAmount,
                request.BudgetAmount,
                request.CreatedAt,
                request.AssignedLeaderUserId,
                request.AssignedGpsUserId
            }, ct);

    public Task<int> AssignApproversAsync(int id, int? leaderUserId, int? gpsUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_AssignApprovers",
            new { Id = id, AssignedLeaderUserId = leaderUserId, AssignedGpsUserId = gpsUserId },
            ct);

    public Task<int> InsertDetailAsync(IssueRequestDetail detail, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_InsertDetail",
            new
            {
                detail.IssueRequestId,
                detail.LineNumber,
                detail.MaterialId,
                detail.WarehouseId,
                detail.RequestedQuantity,
                detail.UnitPrice,
                detail.TotalAmount,
                detail.RequiredDate,
                detail.BudgetRequired,
                detail.PackingRequired,
                detail.FifoRequired,
                detail.MasterMaterialSize,
                detail.Note,
                detail.CreatedAt
            }, ct);

    public Task<int> DeleteDetailsAsync(int requestId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_DeleteDetails", new { RequestId = requestId }, ct);

    public Task<int> DeleteDraftAsync(int requestId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_DeleteDraft", new { Id = requestId }, ct);

    public Task<int> UpdateHeaderAsync(IssueRequest request, byte[] rowVersion, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_UpdateHeader",
            new
            {
                request.Id,
                request.WarehouseId,
                request.RequiredDate,
                request.Purpose,
                request.Notes,
                request.TotalAmount,
                request.BudgetAmount,
                RowVersion = rowVersion,
            }, ct);

    public Task<int> ChangeApprovalStatusAsync(
        int requestId,
        string expectedApprovalStatus,
        string newApprovalStatus,
        string? closingReason,
        DateTime now,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_ChangeApprovalStatus",
            new
            {
                RequestId              = requestId,
                ExpectedApprovalStatus = expectedApprovalStatus,
                NewApprovalStatus      = newApprovalStatus,
                ClosingReason          = closingReason,
                Now                    = now
            }, ct);

    public Task<int> ChangeFulfillmentStatusAsync(
        int requestId,
        string expectedFulfillmentStatus,
        string newFulfillmentStatus,
        decimal? issuedAmount,
        DateTime? completedAt,
        string? closingReason,
        DateTime now,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_ChangeFulfillmentStatus",
            new
            {
                RequestId                 = requestId,
                ExpectedFulfillmentStatus = expectedFulfillmentStatus,
                NewFulfillmentStatus      = newFulfillmentStatus,
                IssuedAmount              = issuedAmount,
                CompletedAt               = completedAt,
                ClosingReason             = closingReason,
                Now                       = now
            }, ct);

    public Task<int> InsertApprovalAsync(IssueApproval approval, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequests_InsertApproval",
            new
            {
                approval.IssueRequestId,
                approval.ApprovalLevel,
                approval.ApproverUserId,
                approval.ApproverUserName,
                approval.Decision,
                approval.Comment,
                approval.DeviceId,
                approval.IPAddress,
                approval.CreatedAt
            }, ct);

    public async Task<IReadOnlyList<IssueApproval>> GetApprovalsAsync(
        int requestId, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<IssueApproval>(
            "dbo.usp_IssueRequests_GetApprovals", new { RequestId = requestId }, ct)).ToList();

    public Task SetCancelStateAsync(int id, string? reason, string? rejectedBecause, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.IssueRequests
            SET CancelReason = ISNULL(@reason, CancelReason), CancelRejectedBecause = @rejectedBecause
            WHERE Id = @id;
            """, new { id, reason, rejectedBecause }, ct);

    public Task ApplyProgressAsync(
        int id, string fulfillmentStatus, long version, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.IssueRequests
            SET FulfillmentStatus = @fulfillmentStatus, WarehouseVersion = @version, UpdatedAt = @now
            WHERE Id = @id AND WarehouseVersion < @version AND FulfillmentStatus <> N'Completed';
            """, new { id, fulfillmentStatus, version, now }, ct);

    public Task<int> SetIssuedQuantityAsync(
        int requestId, int lineId, decimal quantity, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.IssueRequestDetails SET IssuedQuantity = @quantity, UpdatedAt = @now
            WHERE Id = @lineId AND IssueRequestId = @requestId;
            """, new { requestId, lineId, quantity, now }, ct);

    public async Task<string> NextRequestNumberAsync(DateTime now, CancellationToken ct = default)
    {
        const string prefix = "IR";
        var periodKey = now.ToString("yyyyMM");

        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D4}";
    }
}
