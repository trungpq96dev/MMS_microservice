using Microsoft.Extensions.Logging;

namespace MMS.Requisition.Features.IssueRequests;

/// <summary>
/// Vòng đời yêu cầu xuất kho (spec 5).
///
/// Mọi thao tác đổi trạng thái đều theo một khuôn:
///   mở transaction → khóa dòng request → kiểm tra trạng thái hiện tại →
///   đổi trạng thái kèm điều kiện → ghi lịch sử phê duyệt → đụng ngân sách →
///   ghi audit. Lỗi ở bất kỳ bước nào thì rollback tất cả (spec 19.1).
/// </summary>
public sealed class IssueRequestService
{
    private readonly IIssueRequestRepository       _requests;
    private readonly IIssueApprovalRuleRepository  _approvalRules;
    private readonly IssueRequestAccessPolicy     _access;
    private readonly IssueApprovalRuleService      _approvalRuleService;
    private readonly IMaterialRepository           _materials;
    private readonly MaterialRoutingService        _routing;
    private readonly IWarehouseRepository          _warehouses;
    private readonly IUserRepository               _users;
    private readonly BudgetService                 _budget;
    private readonly IOutbox                       _outbox;
    private readonly IUnitOfWork                   _uow;
    private readonly ICurrentUser                  _currentUser;
    private readonly IAuditService                 _audit;
    private readonly IDateTimeProvider             _clock;
    private readonly ILogger<IssueRequestService>  _logger;

    public IssueRequestService(
        IIssueRequestRepository requests,
        IIssueApprovalRuleRepository approvalRules,
        IssueApprovalRuleService approvalRuleService,
        IMaterialRepository materials,
        MaterialRoutingService routing,
        IWarehouseRepository warehouses,
        IUserRepository users,
        BudgetService budget,
        IOutbox outbox,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock,
        ILogger<IssueRequestService> logger,
        IssueRequestAccessPolicy access)
    {
        _access              = access;
        _requests            = requests;
        _approvalRules       = approvalRules;
        _approvalRuleService = approvalRuleService;
        _materials           = materials;
        _routing             = routing;
        _warehouses          = warehouses;
        _users               = users;
        _budget              = budget;
        _outbox              = outbox;
        _uow                 = uow;
        _currentUser         = currentUser;
        _audit               = audit;
        _clock               = clock;
        _logger              = logger;
    }

    private static readonly string[] GpsVisibleStatuses =
    [
        ApprovalStatuses.LeaderApproved,
        ApprovalStatuses.GpsApproved,
        ApprovalStatuses.GpsRejected,
        ApprovalStatuses.CancelRequested,
    ];

    private static readonly string[] WarehouseVisibleStatuses =
    [
        ApprovalStatuses.GpsApproved,
        ApprovalStatuses.CancelRequested,
    ];

    private static readonly string[] NonDraftStatuses =
    [
        ApprovalStatuses.Submitted,
        ApprovalStatuses.LeaderApproved,
        ApprovalStatuses.LeaderRejected,
        ApprovalStatuses.GpsApproved,
        ApprovalStatuses.GpsRejected,
        ApprovalStatuses.Cancelled,
        ApprovalStatuses.CancelRequested,
    ];

    // ------------------------------------------------------------------ đọc --

    public async Task<PagedResult<IssueRequestListItemDto>> SearchAsync(
        PagedQuery query, IssueRequestFilter filter, CancellationToken ct = default)
    {
        await ApplyReadScopeAsync(filter, ct);

        var result = await _requests.SearchAsync(query, filter, ct);

        return result.Map(r => new IssueRequestListItemDto(
            r.Id, r.RequestNumber, r.RequesterFullName, r.DepartmentCode, r.DepartmentName,
            r.WarehouseCode, r.RequestDate, r.Purpose, r.ApprovalStatus, r.FulfillmentStatus,
            r.TotalAmount, r.BudgetAmount, r.LineCount,
            r.LeaderUserName, r.LeaderFullName, r.LeaderApprovedAt, r.GpsApprovedAt, r.GpsDecision));
    }

    public async Task<IssueRequestDetailDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var request = await _requests.GetByIdAsync(id, ct)
                      ?? throw new NotFoundException("Issue request not found.");

        await EnsureCanReadAsync(request, ct);

        return await ToDetailAsync(request, ct);
    }

    // ----------------------------------------------------------------- tạo --

    public async Task<IssueRequestDetailDto> CreateAsync(
        CreateIssueRequestRequest request, CancellationToken ct = default)
    {
        var requesterId = _currentUser.UserId
            ?? throw new UnauthorizedException(ErrorCodes.Unauthorized, "Not authenticated.");

        var requester = await _users.GetByIdAsync(requesterId, ct)
                        ?? throw new NotFoundException("User not found.");

        if (requester.DepartmentId is null)
        {
            throw new BusinessRuleException(
                RequisitionErrors.DepartmentMismatch,
                "Your account is not assigned to any department and cannot create issue requests.");
        }

        await EnsureWarehouseUsableAsync(request.WarehouseId, ct);

        var period = await _budget.GetCurrentPeriodAsync(ct);

        return await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var now   = _clock.UtcNow;
            var lines = await BuildLinesAsync(request.Lines, request.WarehouseId, innerCt);

            var entity = new IssueRequest
            {
                RequestNumber        = await _requests.NextRequestNumberAsync(now, innerCt),
                RequesterUserId      = requesterId,
                DepartmentId         = requester.DepartmentId.Value,
                WarehouseId          = request.WarehouseId,
                BudgetPeriodId       = period.Id,
                RequestDate          = now,
                RequiredDate         = request.RequiredDate,
                Purpose              = request.Purpose.Trim(),
                Notes                = request.Notes?.Trim(),
                ApprovalStatus       = ApprovalStatuses.Draft,
                FulfillmentStatus    = FulfillmentStatuses.NotStarted,
                TotalAmount          = lines.Sum(l => l.TotalAmount),
                BudgetAmount         = lines.Where(l => l.BudgetRequired).Sum(l => l.TotalAmount),
                CreatedAt            = now,
                // Người duyệt chỉ được chụp lúc Submit (sơ đồ v2.2 §4-B): quy tắc
                // Approval Matrix sửa trong lúc phiếu còn nháp vẫn phải có hiệu lực.
                AssignedLeaderUserId = null,
                AssignedGpsUserId    = null,
            };

            entity.Id = await _requests.InsertAsync(entity, innerCt);

            await _budget.AssignIssueRequestCostTrackingAsync(
                entity.Id, entity.DepartmentId, request.CostCenterId, request.WbsCodeId, innerCt);

            foreach (var line in lines)
            {
                line.IssueRequestId = entity.Id;
                line.CreatedAt      = now;
                line.Id             = await _requests.InsertDetailAsync(line, innerCt);
            }

            await _audit.LogAsync(
                AuditActions.Create, AuditEntityTypes.IssueRequest, entity.Id,
                newValue: new { entity.RequestNumber, entity.TotalAmount, entity.BudgetAmount, lineCount = lines.Count },
                description: $"Created issue request {entity.RequestNumber}",
                cancellationToken: innerCt);

            var created = (await _requests.GetByIdAsync(entity.Id, innerCt))!;
            var costTracking = await _budget.GetIssueRequestCostTrackingAsync(entity.Id, innerCt);

            await PublishNoticeAsync("RequestCreated", created, null, innerCt);

            return ToDto(created, null, costTracking);
        }, cancellationToken: ct);
    }

    public async Task DeleteDraftAsync(int id, CancellationToken ct = default)
    {
        await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var existing = await LockAsync(id, innerCt);

            if (existing.ApprovalStatus != ApprovalStatuses.Draft)
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    "Only draft requests can be deleted.");
            }

            var isAdmin = _currentUser.IsInRole(RoleCodes.Admin);
            if (!isAdmin && existing.RequesterUserId != _currentUser.UserId)
            {
                throw new ForbiddenException(
                    ErrorCodes.Forbidden,
                    "Only the requester or an administrator can delete this draft request.");
            }

            var deleted = await _requests.DeleteDraftAsync(id, innerCt);
            if (deleted == 0)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict,
                    "This draft request could not be deleted. Please refresh and try again.");
            }

            await _audit.LogAsync(
                AuditActions.Delete, AuditEntityTypes.IssueRequest, id,
                oldValue: new { existing.RequestNumber, existing.ApprovalStatus, existing.TotalAmount },
                description: $"Deleted draft issue request {existing.RequestNumber}",
                cancellationToken: innerCt);

            return true;
        }, cancellationToken: ct);
    }

    public async Task<IssueRequestDetailDto> UpdateAsync(
        int id, UpdateIssueRequestRequest request, CancellationToken ct = default) =>
        await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var existing = await LockAsync(id, innerCt);

            EnsureOwner(existing);
            await EnsureWarehouseUsableAsync(request.WarehouseId, innerCt);

            if (!ApprovalStatuses.IsEditable(existing.ApprovalStatus))
            {
                throw new BusinessRuleException(
                    RequisitionErrors.RequestNotEditable,
                    "Only draft requests can be edited.");
            }

            var lines    = await BuildLinesAsync(request.Lines, request.WarehouseId, innerCt);
            var previous = new { existing.WarehouseId, existing.Purpose, existing.TotalAmount, existing.BudgetAmount };

            existing.WarehouseId  = request.WarehouseId;
            existing.RequiredDate = request.RequiredDate;
            existing.Purpose      = request.Purpose.Trim();
            existing.Notes        = request.Notes?.Trim();
            existing.TotalAmount  = lines.Sum(l => l.TotalAmount);
            existing.BudgetAmount = lines.Where(l => l.BudgetRequired).Sum(l => l.TotalAmount);

            var rowVersion = RowVersionCodec.Decode(request.RowVersion);
            var affected   = await _requests.UpdateHeaderAsync(existing, rowVersion, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict,
                    "This request was updated by another user. Please refresh and try again.");
            }

            // Bản nháp thì thay toàn bộ dòng: đơn giản và không để lại dòng mồ côi.
            await _requests.DeleteDetailsAsync(id, innerCt);

            if (request.CostCenterId.HasValue || request.WbsCodeId.HasValue)
            {
                await _budget.AssignIssueRequestCostTrackingAsync(
                    id, existing.DepartmentId, request.CostCenterId, request.WbsCodeId, innerCt);
            }

            foreach (var line in lines)
            {
                line.IssueRequestId = id;
                line.CreatedAt      = _clock.UtcNow;
                line.Id             = await _requests.InsertDetailAsync(line, innerCt);
            }

            await _audit.LogAsync(
                AuditActions.Update, AuditEntityTypes.IssueRequest, id,
                oldValue: previous,
                newValue: new { existing.WarehouseId, existing.Purpose, existing.TotalAmount, existing.BudgetAmount },
                description: $"Updated issue request {existing.RequestNumber}",
                cancellationToken: innerCt);

            var updated = await _requests.GetByIdAsync(id, innerCt);

            return await ToDetailAsync(updated!, innerCt);
        }, cancellationToken: ct);

    // ------------------------------------------------------------ chuyển trạng thái --

    /// <summary>Submit: Draft -> Submitted, chờ Leader duyệt. Chưa đụng ngân sách.</summary>
    public Task<IssueRequestDetailDto> SubmitAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await LockAsync(id, innerCt);

            EnsureOwner(request);
            EnsureStatus(request, ApprovalStatuses.Draft);

            var details = await _requests.GetDetailsAsync(id, innerCt);

            if (details.Count == 0)
            {
                throw new BusinessRuleException(
                    RequisitionErrors.RequestEmpty, "Issue request has no material lines.");
            }

            // Chụp Leader / GPS phụ trách theo Approval Matrix tại thời điểm Submit
            // (sơ đồ v2.2 §4-B). Guard duyệt và hàng chờ Leader đều đọc từ snapshot này.
            var resolved = await _approvalRuleService.ResolveForUserAsync(request.RequesterUserId, innerCt);
            await _requests.AssignApproversAsync(
                id, resolved.LeaderApproverUserId, resolved.GpsApproverUserId, innerCt);
            request.AssignedLeaderUserId = resolved.LeaderApproverUserId;
            request.AssignedGpsUserId    = resolved.GpsApproverUserId;

            await TransitionAsync(request, ApprovalStatuses.Draft, ApprovalStatuses.Submitted, null, innerCt);

            await _audit.LogAsync(
                AuditActions.Submit, AuditEntityTypes.IssueRequest, id,
                newValue: new { request.RequestNumber, request.TotalAmount, request.BudgetAmount },
                description: $"Submitted issue request {request.RequestNumber}",
                cancellationToken: innerCt);

            var submitted = (await _requests.GetByIdAsync(id, innerCt))!;

            await PublishNoticeAsync("RequestSubmitted", submitted, null, innerCt);

            return await ToDetailAsync(submitted, innerCt);
        }, cancellationToken: ct);

    /// <summary>
    /// Leader approve: đúng 6 bước spec 19.1. Đây là chỗ duy nhất ngân sách bị
    /// trừ trong toàn bộ vòng đời request.
    /// </summary>
    public Task<IssueRequestDetailDto> ApproveByLeaderAsync(
        int id, ApprovalDecisionRequest decision, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            // 1. Khóa và kiểm tra trạng thái.
            var request = await LockAsync(id, innerCt);
            await EnsureLeaderCanApproveAsync(request, innerCt);
            EnsureStatus(request, ApprovalStatuses.Submitted);

            // 2-3-4. Kiểm tra và giữ chỗ ngân sách. BudgetAmount đã loại sẵn các
            // dòng miễn budget nên vật tư miễn budget không sinh giao dịch giả.
            await _budget.ReserveAsync(request, request.BudgetAmount, innerCt);

            // 5. Đổi trạng thái; LeaderApproved chính là "chờ GPS" của spec.
            await TransitionAsync(
                request, ApprovalStatuses.Submitted, ApprovalStatuses.LeaderApproved, null, innerCt);

            await RecordApprovalAsync(
                request, ApprovalLevels.Leader, ApprovalDecisions.Approved, decision.Comment, innerCt);

            // 6. Audit.
            await _audit.LogAsync(
                AuditActions.Approve, AuditEntityTypes.IssueRequest, id,
                newValue: new { level = ApprovalLevels.Leader, request.BudgetAmount, comment = decision.Comment },
                description: $"Leader approved issue request {request.RequestNumber}",
                cancellationToken: innerCt);

            var approved = (await _requests.GetByIdAsync(id, innerCt))!;

            await PublishNoticeAsync("LeaderApproved", approved, decision.Comment, innerCt);

            return await ToDetailAsync(approved, innerCt);
        }, cancellationToken: ct);

    /// <summary>Leader reject: không trừ ngân sách, bắt buộc có lý do.</summary>
    public Task<IssueRequestDetailDto> RejectByLeaderAsync(
        int id, ApprovalDecisionRequest decision, CancellationToken ct = default) =>
        RejectAsync(id, ApprovalLevels.Leader, ApprovalStatuses.Submitted,
            ApprovalStatuses.LeaderRejected, decision, refund: false, ct);

    /// <summary>GPS approve: không trừ ngân sách lần hai (spec 4.4).</summary>
    public Task<IssueRequestDetailDto> ApproveByGpsAsync(
        int id, ApprovalDecisionRequest decision, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await LockAsync(id, innerCt);
            await EnsureGpsCanApproveAsync(request, innerCt);
            EnsureStatus(request, ApprovalStatuses.LeaderApproved);

            // Spec 4.4: GPS kiểm tra lại vật tư và kho còn hợp lệ. Giữa lúc Leader
            // duyệt và lúc GPS duyệt có thể cách nhau nhiều ngày, đủ để một vật tư
            // bị ngừng sử dụng. Cho qua thì kho nhận lệnh lấy một thứ không còn
            // được phép xuất.
            await EnsureStillIssuableAsync(request, innerCt);

            await TransitionAsync(
                request, ApprovalStatuses.LeaderApproved, ApprovalStatuses.GpsApproved, null, innerCt);

            await RecordApprovalAsync(
                request, ApprovalLevels.Gps, ApprovalDecisions.Approved, decision.Comment, innerCt);

            await _audit.LogAsync(
                AuditActions.Approve, AuditEntityTypes.IssueRequest, id,
                newValue: new { level = ApprovalLevels.Gps, comment = decision.Comment },
                description: $"GPS approved issue request {request.RequestNumber}, ready for picking",
                cancellationToken: innerCt);

            await PublishApprovedAsync(request, innerCt);

            var approved = (await _requests.GetByIdAsync(id, innerCt))!;

            await PublishNoticeAsync("GpsApproved", approved, decision.Comment, innerCt);

            return await ToDetailAsync(approved, innerCt);
        }, cancellationToken: ct);

    /// <summary>GPS reject: hoàn toàn bộ khoản đã giữ chỗ, đúng một lần (OQ-01).</summary>
    public Task<IssueRequestDetailDto> RejectByGpsAsync(
        int id, ApprovalDecisionRequest decision, CancellationToken ct = default) =>
        RejectAsync(id, ApprovalLevels.Gps, ApprovalStatuses.LeaderApproved,
            ApprovalStatuses.GpsRejected, decision, refund: true, ct);

    /// <summary>
    /// Hủy yêu cầu (OQ-02). Requester hủy được request của mình, GPS và Admin hủy
    /// được mọi request. Đã giữ chỗ ngân sách thì hoàn lại.
    ///
    /// Không gửi email: bảng spec 14 không có sự kiện hủy, và spec 25 nói rõ
    /// không tự thêm quy tắc nghiệp vụ chưa được định nghĩa. Nếu cần thì thêm
    /// một dòng vào EmailEventTypes là đủ, hạ tầng đã sẵn.
    /// </summary>
    public Task<IssueRequestDetailDto> CancelAsync(
        int id, CancelIssueRequestRequest request, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            if (string.IsNullOrWhiteSpace(request.Reason))
            {
                throw new BusinessRuleException(ErrorCodes.ReasonRequired, "Cancellation reason is required.");
            }

            var existing = await LockAsync(id, innerCt);

            var isPrivileged = _currentUser.IsInRole(RoleCodes.Gps) || _currentUser.IsInRole(RoleCodes.Admin);

            if (!isPrivileged)
            {
                EnsureOwner(existing);
            }

            if (existing.ApprovalStatus == ApprovalStatuses.Draft)
            {
                // Bản nháp chưa vào quy trình, hủy thẳng.
                await TransitionAsync(existing, ApprovalStatuses.Draft, ApprovalStatuses.Cancelled,
                    request.Reason.Trim(), innerCt);
            }
            else
            {
                if (!ApprovalStatuses.IsCancellable(existing.ApprovalStatus))
                {
                    // E32: phiếu đã GPS duyệt mà kho hết hàng thì không có
                    // đường ra. Đóng thiếu đòi phải có người nhận phiên và lấy
                    // được ít nhất một thứ; không lấy được gì thì phiếu treo
                    // mãi và tiền giữ chỗ nằm đó. Chưa động tới hàng thì vẫn
                    // phải hủy được.
                    if (existing.ApprovalStatus != ApprovalStatuses.GpsApproved)
                    {
                        throw new BusinessRuleException(
                                ErrorCodes.InvalidStatusTransition,
                                $"A request in '{existing.ApprovalStatus}' status can no longer be cancelled.")
                            .With("currentStatus", existing.ApprovalStatus);
                    }

                    if (existing.FulfillmentStatus == FulfillmentStatuses.Completed)
                    {
                        throw new BusinessRuleException(
                                ErrorCodes.InvalidStatusTransition,
                                "Stock has already been issued for this request and it can no longer be cancelled.")
                            .With("currentStatus", existing.ApprovalStatus);
                    }

                    return await RequestCancellationAsync(existing, request.Reason.Trim(), innerCt);
                }

                var from = existing.ApprovalStatus;

                // Đã qua Leader thì tiền đang bị giữ chỗ, phải nhả ra. Qua GPS
                // cũng vậy: GPS duyệt không trừ thêm lần nữa, nên khoản giữ
                // chỗ từ bước Leader vẫn còn nguyên.
                if (from is ApprovalStatuses.LeaderApproved)
                {
                    await _budget.RefundAsync(existing, existing.BudgetAmount,
                        $"Budget refunded due to cancellation of request {existing.RequestNumber}", innerCt);
                }

                await TransitionAsync(existing, from, ApprovalStatuses.Cancelled, request.Reason.Trim(), innerCt);
            }

            await _audit.LogAsync(
                AuditActions.Cancel, AuditEntityTypes.IssueRequest, id,
                newValue: new { reason = request.Reason.Trim() },
                description: $"Cancelled issue request {existing.RequestNumber}",
                cancellationToken: innerCt);

            return await ToDetailAsync((await _requests.GetByIdAsync(id, innerCt))!, innerCt);
        }, cancellationToken: ct);

    // ---------------------------------------------------------------- nội bộ --

    /// <summary>
    /// Phiếu đã sang kho thì chỉ kho biết có ai động vào hàng chưa. Ngân sách
    /// vẫn giữ chỗ cho tới khi kho trả lời (IssueFulfillmentService).
    /// </summary>
    private async Task<IssueRequestDetailDto> RequestCancellationAsync(
        IssueRequest request, string reason, CancellationToken ct)
    {
        await TransitionAsync(
            request, ApprovalStatuses.GpsApproved, ApprovalStatuses.CancelRequested, null, ct);
        await _requests.SetCancelStateAsync(request.Id, reason, rejectedBecause: null, ct);

        await _outbox.EnqueueAsync(new IssueCancelRequested(
            request.Id, request.RequestNumber, reason,
            new EventActor(_currentUser.UserId, _currentUser.UserName)), ct);

        await _audit.LogAsync(
            AuditActions.Cancel, AuditEntityTypes.IssueRequest, request.Id,
            newValue: new { reason, status = ApprovalStatuses.CancelRequested },
            description: $"Requested cancellation of issue request {request.RequestNumber}; waiting for warehouse",
            cancellationToken: ct);

        return await ToDetailAsync((await _requests.GetByIdAsync(request.Id, ct))!, ct);
    }

    /// <summary>Để Notification gửi thư. Ma trận duyệt là dữ liệu của service này nên gửi kèm luôn.</summary>
    private async Task PublishNoticeAsync(string eventType, IssueRequest r, string? comment, CancellationToken ct)
    {
        var rule = await _approvalRules.ResolveForUserAsync(r.RequesterUserId, ct);

        await _outbox.EnqueueAsync(new IssueRequestNotice(
            eventType, r.Id, r.RequestNumber, r.RequesterUserId, r.DepartmentId, r.WarehouseId,
            r.Purpose, r.ApprovalStatus, r.TotalAmount, r.BudgetAmount, comment,
            rule is null ? null : new IssueNoticeApprovers(
                rule.LeaderEmail, rule.LeaderFullName, rule.BackupLeaderEmail, rule.BackupLeaderFullName,
                rule.GpsEmail, rule.GpsFullName, rule.CcEmails),
            [.. r.Details.Select(d => new IssueNoticeLine(d.MaterialId, d.RequestedQuantity, d.UnitPrice, d.TotalAmount))],
            new EventActor(_currentUser.UserId, _currentUser.UserName)), ct);
    }

    private async Task PublishApprovedAsync(IssueRequest request, CancellationToken ct)
    {
        var lines = await _requests.GetDetailsAsync(request.Id, ct);
        var rule  = await _approvalRules.ResolveForUserAsync(request.RequesterUserId, ct);

        await _outbox.EnqueueAsync(new IssueRequestApproved(
            request.Id, request.RequestNumber, request.RequesterUserId, request.DepartmentId, request.WarehouseId,
            request.AssignedLeaderUserId, rule?.BackupLeaderUserId, request.AssignedGpsUserId,
            request.RequestDate, request.RequiredDate, request.Purpose, request.Notes,
            request.TotalAmount, request.BudgetAmount, _clock.UtcNow,
            [.. lines.Select(l => new ApprovedIssueLine(
                l.Id, l.LineNumber, l.MaterialId, l.WarehouseId, l.RequestedQuantity,
                l.UnitPrice, l.TotalAmount, l.RequiredDate,
                l.BudgetRequired, l.PackingRequired, l.FifoRequired, l.MasterMaterialSize, l.Note))]), ct);
    }

    private Task<IssueRequestDetailDto> RejectAsync(
        int id,
        string level,
        string expectedStatus,
        string newStatus,
        ApprovalDecisionRequest decision,
        bool refund,
        CancellationToken ct) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            if (string.IsNullOrWhiteSpace(decision.Comment))
            {
                throw new BusinessRuleException(
                    ErrorCodes.ReasonRequired, "Rejection reason is required.");
            }

            var request = await LockAsync(id, innerCt);

            if (level == ApprovalLevels.Leader)
            {
                await EnsureLeaderCanApproveAsync(request, innerCt);
            }
            else if (level == ApprovalLevels.Gps)
            {
                await EnsureGpsCanApproveAsync(request, innerCt);
            }

            EnsureStatus(request, expectedStatus);

            if (refund)
            {
                await _budget.RefundAsync(request, request.BudgetAmount,
                    $"Budget refunded due to {level} rejection of request {request.RequestNumber}", innerCt);
            }

            await TransitionAsync(request, expectedStatus, newStatus, decision.Comment.Trim(), innerCt);

            await RecordApprovalAsync(
                request, level, ApprovalDecisions.Rejected, decision.Comment.Trim(), innerCt);

            await _audit.LogAsync(
                AuditActions.Reject, AuditEntityTypes.IssueRequest, id,
                newValue: new { level, reason = decision.Comment.Trim(), refunded = refund ? request.BudgetAmount : 0 },
                description: $"{level} rejected issue request {request.RequestNumber}",
                cancellationToken: innerCt);

            var rejected = (await _requests.GetByIdAsync(id, innerCt))!;

            await PublishNoticeAsync(level == ApprovalLevels.Leader ? "LeaderRejected" : "GpsRejected", rejected, decision.Comment.Trim(), innerCt);

            return await ToDetailAsync(rejected, innerCt);
        }, cancellationToken: ct);

    private async Task<IssueRequest> LockAsync(int id, CancellationToken ct) =>
        await _requests.GetForUpdateAsync(id, ct)
        ?? throw new NotFoundException("Issue request not found.");

    private static void EnsureStatus(IssueRequest request, string expected)
    {
        if (request.ApprovalStatus != expected)
        {
            throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    $"Request is currently in '{request.ApprovalStatus}' status and cannot perform this action.")
                .With("currentStatus", request.ApprovalStatus)
                .With("expectedStatus", expected);
        }
    }

    /// <summary>
    /// Kiểm tra quyền duyệt Cấp 1 (Leader) theo Ma trận phê duyệt (IssueApprovalRules):
    /// - Nếu phiếu đã snapshot AssignedLeaderUserId -> đúng Leader đó hoặc BackupLeader trong rule mới duyệt được.
    /// - Nếu phiếu cũ chưa có AssignedLeaderUserId -> kiểm tra cùng phòng ban như trước.
    /// - Admin luôn được phép để vận hành / hỗ trợ khẩn cấp.
    /// </summary>
    private async Task EnsureLeaderCanApproveAsync(IssueRequest request, CancellationToken ct)
    {
        if (_currentUser.IsInRole(RoleCodes.Admin))
        {
            return;
        }

        var approver = await _users.GetByIdAsync(
                           _currentUser.UserId ?? 0, ct)
                       ?? throw new UnauthorizedException(ErrorCodes.Unauthorized, "Not authenticated.");

        if (request.AssignedLeaderUserId.HasValue)
        {
            if (request.AssignedLeaderUserId.Value == approver.Id)
            {
                return;
            }

            var rule = await _approvalRules.ResolveForUserAsync(request.RequesterUserId, ct);
            if (rule?.BackupLeaderUserId == approver.Id)
            {
                return;
            }

            if (approver.DepartmentId != request.DepartmentId)
            {
                throw new ForbiddenException(
                        RequisitionErrors.DepartmentMismatch,
                        "This request belongs to another department; only the assigned Leader can approve it.")
                    .With("requestDepartmentId", request.DepartmentId)
                    .With("approverDepartmentId", approver.DepartmentId);
            }

            throw new ForbiddenException(
                ErrorCodes.Forbidden,
                "This request is assigned to another approver under the Issue Approval Matrix.");
        }

        if (approver.DepartmentId != request.DepartmentId)
        {
            throw new ForbiddenException(
                    RequisitionErrors.DepartmentMismatch,
                    "This request belongs to another department; only that department's Leader can approve it.")
                .With("requestDepartmentId", request.DepartmentId)
                .With("approverDepartmentId", approver.DepartmentId);
        }
    }

    /// <summary>
    /// Guard cấp 2 (sơ đồ v2.2 §4-C, "guard hai tầng y hệt chạy lại ở cấp 2"): khi phiếu
    /// đã chụp AssignedGpsUserId thì chỉ đúng người đó hoặc Admin được duyệt / từ chối.
    /// Phiếu chưa có snapshot (tạo trước Approval Matrix) giữ quy tắc cũ: ai có vai GPS
    /// đều duyệt được, policy ở controller đã chặn các vai khác.
    /// </summary>
    private async Task EnsureGpsCanApproveAsync(IssueRequest request, CancellationToken ct)
    {
        if (_currentUser.IsInRole(RoleCodes.Admin) || !request.AssignedGpsUserId.HasValue)
        {
            return;
        }

        var approverId = _currentUser.UserId
                         ?? throw new UnauthorizedException(ErrorCodes.Unauthorized, "Not authenticated.");

        if (request.AssignedGpsUserId.Value == approverId)
        {
            return;
        }

        throw new ForbiddenException(
                ErrorCodes.Forbidden,
                "This request is assigned to another GPS approver under the Issue Approval Matrix.")
            .With("assignedGpsUserId", request.AssignedGpsUserId.Value);
    }

    /// <summary>
    /// Kiểm tra lại các dòng vật tư trước khi mở đường cho picking (spec 4.4).
    /// Chỉ chặn ở đây chứ không tự sửa yêu cầu: bỏ bớt dòng hộ người dùng nghĩa là
    /// duyệt một yêu cầu khác với yêu cầu họ gửi đi.
    /// </summary>
    private async Task EnsureStillIssuableAsync(IssueRequest request, CancellationToken ct)
    {
        // LockAsync chỉ đọc header; phải lấy dòng riêng, nếu không vòng lặp chạy
        // rỗng và kiểm tra này im lặng không làm gì.
        var details = await _requests.GetDetailsAsync(request.Id, ct);

        foreach (var line in details)
        {
            var material = await _materials.GetByIdAsync(line.MaterialId, ct);

            if (material is null || !material.IsActive)
            {
                throw new BusinessRuleException(
                        RequisitionErrors.MaterialInactive,
                        $"Material {line.MaterialCode} is inactive and cannot be approved for issue. "
                        + "The requester must create a new request.")
                    .With("materialCode", line.MaterialCode);
            }
        }
    }

    /// <summary>
    /// Kho phải có thật và còn hoạt động. Thiếu bước này thì một WarehouseId sai
    /// chỉ vỡ ở ràng buộc khóa ngoại lúc INSERT, và người dùng nhận về 500 kèm
    /// thông báo của SQL Server thay vì một lỗi đọc được (spec 19.3).
    /// </summary>
    private async Task EnsureWarehouseUsableAsync(int warehouseId, CancellationToken ct)
    {
        var warehouse = await _warehouses.GetByIdAsync(warehouseId, ct)
                        ?? throw new NotFoundException(
                            $"Warehouse #{warehouseId} was not found.");

        if (!warehouse.IsActive)
        {
            throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, $"Warehouse {warehouse.Code} is inactive.")
                .With("warehouseCode", warehouse.Code);
        }
    }

    /// <summary>
    /// Áp phạm vi nhìn dữ liệu theo vai trò cho danh sách yêu cầu xuất (kể cả hàng chờ duyệt):
    /// - Admin: thấy toàn bộ.
    /// - Accounting / PM: thấy toàn bộ đơn đã gửi duyệt trở đi (ẩn bản nháp).
    /// - GPS: chỉ thấy đơn đã qua Leader duyệt trở đi (LeaderApproved, GPSApproved, GPSRejected).
    /// - Leader: chỉ thấy đơn thuộc phòng ban mình và đã gửi duyệt trở đi (ẩn bản nháp).
    /// - WarehouseStaff: chỉ thấy đơn đã duyệt đủ 2 cấp (GPSApproved) để lấy hàng.
    /// - Requester: chỉ thấy đơn của chính mình (mọi trạng thái kể cả nháp).
    /// </summary>
    private async Task ApplyReadScopeAsync(IssueRequestFilter filter, CancellationToken ct)
    {
        // Luôn đặt lại để tránh client truyền query string tự mở rộng phạm vi.
        filter.AllowedApprovalStatuses = null;
        filter.ViewerUserId            = null;
        filter.ApproverLeaderUserId    = null;

        if (_currentUser.IsInRole(RoleCodes.Admin))
        {
            return;
        }

        // Ở danh sách thường (không phải hàng chờ duyệt theo cấp), người tạo luôn xem được chính phiếu của mình.
        var viewerId = string.IsNullOrWhiteSpace(filter.PendingForLevel)
            ? _currentUser.UserId
            : null;

        if (_currentUser.IsInRole(RoleCodes.Accounting)
            || _currentUser.IsInRole(RoleCodes.Pm)
            || _currentUser.IsInRole(RoleCodes.WarehouseManager)
            || _currentUser.IsInRole(RoleCodes.Buyer)
            || _currentUser.IsInRole(RoleCodes.Viewer))
        {
            filter.AllowedApprovalStatuses = NonDraftStatuses;
            filter.ViewerUserId            = viewerId;
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Gps))
        {
            filter.AllowedApprovalStatuses = GpsVisibleStatuses;
            filter.ViewerUserId            = viewerId;
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Leader))
        {
            var approver = await _users.GetByIdAsync(_currentUser.UserId ?? 0, ct);
            filter.DepartmentId            = approver?.DepartmentId ?? -1;
            filter.ApproverLeaderUserId    = _currentUser.UserId ?? -1;
            filter.AllowedApprovalStatuses = NonDraftStatuses;
            filter.ViewerUserId            = viewerId;
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.WarehouseStaff))
        {
            filter.AllowedApprovalStatuses = WarehouseVisibleStatuses;
            filter.ViewerUserId            = viewerId;
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Requester))
        {
            filter.RequesterUserId = _currentUser.UserId ?? -1;
            return;
        }

        // Vai trò không xác định: đóng chặt theo mặc định.
        filter.AllowedApprovalStatuses = Array.Empty<string>();
    }

    /// <summary>
    /// Luật "ai xem được yêu cầu này" nay nằm ở
    /// <see cref="IssueRequestAccessPolicy"/>, để màn lấy hàng cũng hỏi đúng
    /// chỗ ấy thay vì đi vòng qua (C20).
    /// </summary>
    private Task EnsureCanReadAsync(IssueRequest request, CancellationToken ct) =>
        _access.EnsureCanReadAsync(request, ct);

    private void EnsureOwner(IssueRequest request)
    {
        if (request.RequesterUserId != _currentUser.UserId)
        {
            throw new ForbiddenException(
                RequisitionErrors.NotRequestOwner, "Only the requester can perform this action on the request.");
        }
    }

    /// <summary>
    /// Đổi trạng thái kèm điều kiện trạng thái cũ. Không đổi được dòng nào nghĩa
    /// là có người vừa xử lý xong trước — trả 409 thay vì ghi đè quyết định của họ.
    /// </summary>
    private async Task TransitionAsync(
        IssueRequest request, string from, string to, string? closingReason, CancellationToken ct)
    {
        var affected = await _requests.ChangeApprovalStatusAsync(
            request.Id, from, to, closingReason, _clock.UtcNow, ct);

        if (affected == 0)
        {
            _logger.LogWarning(
                "Request {RequestId} left status {From} before transitioning to {To}.",
                request.Id, from, to);

            throw new ConflictException(
                    RequisitionErrors.RequestAlreadyDecided,
                    "This request was just processed by another user. Please refresh to see the latest status.")
                .With("expectedStatus", from);
        }

        request.ApprovalStatus = to;

    }

    private Task RecordApprovalAsync(
        IssueRequest request, string level, string decision, string? comment, CancellationToken ct) =>
        _requests.InsertApprovalAsync(new IssueApproval
        {
            IssueRequestId   = request.Id,
            ApprovalLevel    = level,
            ApproverUserId   = _currentUser.UserId!.Value,
            ApproverUserName = _currentUser.UserName ?? string.Empty,
            Decision         = decision,
            Comment          = comment,
            DeviceId         = _currentUser.DeviceId,
            IPAddress        = _currentUser.IpAddress,
            CreatedAt        = _clock.UtcNow,
        }, ct);

    /// <summary>
    /// Dựng dòng chi tiết từ input, chụp lại giá và cờ nghiệp vụ của vật tư tại
    /// thời điểm này (spec 5.2). Giá lấy từ master data chứ không nhận từ client,
    /// nếu không ai cũng tự đặt giá 0 để lách kiểm tra ngân sách.
    /// </summary>
    private async Task<List<IssueRequestDetail>> BuildLinesAsync(
        IReadOnlyList<IssueRequestLineInput> inputs, int warehouseId, CancellationToken ct)
    {
        if (inputs.Count == 0)
        {
            throw new BusinessRuleException(RequisitionErrors.RequestEmpty, "Issue request must contain at least one material line.");
        }

        var duplicate = inputs.GroupBy(i => i.MaterialId).FirstOrDefault(g => g.Count() > 1);

        if (duplicate is not null)
        {
            throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Each material can appear only once in an issue request.")
                .With("materialId", duplicate.Key);
        }

        var lines = new List<IssueRequestDetail>(inputs.Count);
        var resolvedMaterials = new List<Material>(inputs.Count);
        var lineNumber = 1;

        foreach (var input in inputs)
        {
            var material = await _materials.GetByIdAsync(input.MaterialId, ct)
                           ?? throw new NotFoundException(
                               $"Material #{input.MaterialId} was not found.");

            if (!material.IsActive)
            {
                throw new BusinessRuleException(
                        RequisitionErrors.MaterialInactive,
                        $"Material {material.MaterialCode} is inactive.")
                    .With("materialCode", material.MaterialCode);
            }

            if (material.ExpiryDate.HasValue && material.ExpiryDate.Value < DateOnly.FromDateTime(DateTime.Today))
            {
                throw new BusinessRuleException(
                        RequisitionErrors.MaterialInactive,
                        $"Material {material.MaterialCode} has expired ({material.ExpiryDate.Value:dd/MM/yyyy}).")
                    .With("materialCode", material.MaterialCode);
            }

            resolvedMaterials.Add(material);

            lines.Add(new IssueRequestDetail
            {
                LineNumber         = lineNumber++,
                MaterialId         = material.Id,
                WarehouseId        = warehouseId,
                RequestedQuantity  = input.RequestedQuantity,
                UnitPrice          = material.StandardPrice,
                TotalAmount        = decimal.Round(input.RequestedQuantity * material.StandardPrice, 2),
                RequiredDate       = input.RequiredDate,
                BudgetRequired     = material.BudgetRequired,
                PackingRequired    = material.PackingRequired,
                FifoRequired       = material.FIFORequired,
                MasterMaterialSize = material.MasterMaterialSize,
                Note               = input.Note?.Trim(),
            });
        }

        _routing.ValidateIssueRequestRouting(resolvedMaterials, warehouseId);

        return lines;
    }

    /// <summary>
    /// Trả về đủ như lúc mở phiếu. Màn chi tiết thay cả phiếu bằng kết quả của thao tác,
    /// nên thiếu Cost Center / WBS ở đây là hai ô ấy biến mất sau khi bấm duyệt.
    /// </summary>
    private async Task<IssueRequestDetailDto> ToDetailAsync(IssueRequest request, CancellationToken ct) => ToDto(
        request,
        await _budget.FindDepartmentBudgetAsync(request.DepartmentId, request.BudgetPeriodId, ct),
        await _budget.GetIssueRequestCostTrackingAsync(request.Id, ct));

    private static IssueRequestDetailDto ToDto(
        IssueRequest r,
        DepartmentBudget? deptBudget = null,
        IssueRequestCostTrackingRow? costTracking = null) =>
        new(r.Id, r.RequestNumber, r.RequesterUserId, r.RequesterUserName, r.RequesterFullName,
            r.DepartmentId, r.DepartmentCode, r.DepartmentName,
            r.WarehouseId, r.WarehouseCode, r.WarehouseName,
            r.BudgetPeriodId, r.BudgetPeriodCode,
            r.RequestDate, r.RequiredDate, r.Purpose, r.Notes,
            r.ApprovalStatus, r.FulfillmentStatus,
            r.TotalAmount, r.BudgetAmount, r.IssuedAmount,
            r.SubmittedAt, r.CompletedAt, r.ClosingReason,
            r.CreatedAt, r.UpdatedAt, RowVersionCodec.Encode(r.RowVersion),
            [.. r.Details.Select(d => new IssueRequestLineDto(
                d.Id, d.LineNumber, d.MaterialId, d.MaterialCode, d.MaterialName, d.UomCode,
                d.WarehouseId, d.WarehouseCode,
                d.RequestedQuantity, d.IssuedQuantity, d.RemainingQuantity,
                d.UnitPrice, d.TotalAmount, d.RequiredDate,
                d.BudgetRequired, d.PackingRequired, d.FifoRequired, d.MasterMaterialSize, d.Note))],
            [.. r.Approvals.Select(a => new IssueApprovalDto(
                a.Id, a.ApprovalLevel, a.ApproverUserId, a.ApproverUserName,
                a.Decision, a.Comment, a.CreatedAt))],
            r.LeaderUserName, r.LeaderFullName, r.LeaderApprovedAt, r.GpsApprovedAt,
            deptBudget is null ? null : deptBudget.BudgetAmount + deptBudget.AdjustedAmount,
            deptBudget?.AvailableAmount,
            deptBudget?.UsedAmount,
            deptBudget?.ReservedAmount,
            costTracking?.CostCenterId,
            costTracking?.CostCenterCode,
            costTracking?.CostCenterName,
            costTracking?.WbsCodeId,
            costTracking?.WbsCode,
            costTracking?.WbsName,
            r.CancelRejectedBecause);
}
