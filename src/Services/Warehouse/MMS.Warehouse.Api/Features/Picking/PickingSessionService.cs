using Microsoft.Extensions.Logging;

namespace MMS.Warehouse.Features.Picking;

/// <summary>Ai đang giữ phiếu: nhận, thả, thu hồi. Một phiếu một người nhờ chỉ mục duy nhất trên PickingSessions.</summary>
public sealed class PickingSessionService(
    IPickingRepository picking,
    IPickOrderRepository requests,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IAuditService audit,
    IDateTimeProvider clock,
    ILogger<PickingSessionService> logger,
    PickingBoardService board,
    PickingSessionGuard guard)
{
    private readonly IPickingRepository _picking = picking;
    private readonly IPickOrderRepository _requests = requests;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IAuditService _audit = audit;
    private readonly IDateTimeProvider _clock = clock;
    private readonly ILogger<PickingSessionService> _logger = logger;
    private readonly PickingBoardService _board = board;
    private readonly PickingSessionGuard _guard = guard;

    // ----------------------------------------------------------- giữ chỗ --

    /// <summary>Nhận yêu cầu về mình để lấy hàng (spec 7.2 bước 5).</summary>
    public Task<PickingBoardDto> ClaimAsync(string requestNumber, CancellationToken ct = default) =>
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByNumberAsync(requestNumber.Trim(), innerCt)
                          ?? throw new NotFoundException($"No issue request found with number {requestNumber}.");

            EnsurePickable(request);

            var now      = _clock.UtcNow;
            var existing = await _picking.GetActiveSessionAsync(request.Id, innerCt);

            if (existing is not null)
            {
                // Chính mình đang giữ: bấm lại trên tablet khác hoặc sau khi mất
                // mạng không được coi là lỗi.
                if (existing.ClaimedByUserId == _currentUser.UserId)
                {
                    return await _board.BuildBoardAsync(request, innerCt);
                }

                if (existing.ExpiresAt > now)
                {
                    throw new ConflictException(
                            WarehouseErrors.PickingAlreadyClaimed,
                            $"This request is currently being picked by {existing.ClaimedByFullName ?? existing.ClaimedByUserName}.")
                        .With("claimedByUserName", existing.ClaimedByUserName)
                        .With("claimedByFullName", existing.ClaimedByFullName)
                        .With("expiresAt", existing.ExpiresAt);
                }

                // Hết hạn mà job nền chưa kịp chạy: thu hồi ngay tại đây thay vì
                // bắt người đứng ở kho chờ đến lượt quét của job.
                await _picking.ReleaseSessionAsync(
                    existing.Id, PickingReleaseTypes.AutoReleased, null,
                    "Expired; auto-released when claimed by another operator", now, innerCt);

                await AuditSessionAsync(AuditActions.PickingAutoRelease, existing, request,
                    "Claim expired; auto-released", innerCt);
            }

            var timeout = _guard.ClaimTimeout;
            var session = new PickingSession
            {
                IssueRequestId  = request.Id,
                ClaimedByUserId = _currentUser.UserId!.Value,
                ClaimedAt       = now,
                ExpiresAt       = now.Add(timeout),
                DeviceId        = _currentUser.DeviceId,
                CreatedAt       = now,
            };

            try
            {
                session.Id = await _picking.InsertSessionAsync(session, innerCt);
            }
            catch (DuplicateClaimException)
            {
                // Hai tablet bấm nhận trong cùng một khoảnh khắc: chỉ mục duy
                // nhất của database vừa quyết định ai thắng (spec 7.3).
                var winner = await _picking.GetActiveSessionAsync(request.Id, innerCt);

                throw new ConflictException(
                        WarehouseErrors.PickingAlreadyClaimed,
                        $"This request was just claimed by {winner?.ClaimedByFullName ?? "another user"}.")
                    .With("claimedByUserName", winner?.ClaimedByUserName);
            }

            // Bắt đầu lấy hàng thì chuyển trạng thái fulfillment; nhận lại một
            // yêu cầu đang dở (PartiallyIssued) thì giữ nguyên trạng thái đó.
            if (request.FulfillmentStatus == PickOrderFulfillment.NotStarted)
            {
                await _requests.ChangeFulfillmentStatusAsync(
                    request.Id, PickOrderFulfillment.NotStarted, PickOrderFulfillment.Picking,
                    null, null, null, now, innerCt);
            }

            await AuditSessionAsync(AuditActions.PickingClaim, session, request,
                $"Claimed picking for request {request.RequestNumber}", innerCt);

            var refreshed = await _requests.GetByIdAsync(request.Id, innerCt);

            return await _board.BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>Người đang giữ tự thả, hoặc GPS/Admin cưỡng chế (OQ-06).</summary>
    public Task<PickingBoardDto> ReleaseAsync(
        int requestId, string? reason, bool force, CancellationToken ct = default) =>
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            var session = await _picking.GetActiveSessionAsync(requestId, innerCt)
                          ?? throw new BusinessRuleException(
                              WarehouseErrors.NoActiveClaim, "No one is currently picking this request.");

            if (force)
            {
                // Hỏi quyền, không hỏi tên role. Gắn cứng "GPS hoặc Admin" làm
                // mọi chỉnh sửa phân quyền ở System -> Roles thành vô nghĩa:
                // Admin cấp Picking.ForceRelease cho tổ trưởng kho, nút hiện
                // lên, bấm vào thì 403 (OQ-06, E36).
                if (!await _guard.CanForceReleaseAsync(innerCt))
                {
                    throw new ForbiddenException(
                        ErrorCodes.Forbidden,
                        "You do not have permission to force-release a picking session.");
                }

                // Cưỡng chế lấy yêu cầu khỏi tay người khác là việc phải giải
                // thích được về sau, nên lý do là bắt buộc (OQ-06).
                if (string.IsNullOrWhiteSpace(reason))
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ReasonRequired, "Force-release reason is required.");
                }
            }
            else if (session.ClaimedByUserId != _currentUser.UserId)
            {
                throw new ForbiddenException(
                    WarehouseErrors.NotClaimOwner, "Only the current session holder can release this picking session.");
            }

            var now  = _clock.UtcNow;
            var type = force ? PickingReleaseTypes.ForceReleased : PickingReleaseTypes.Released;

            var affected = await _picking.ReleaseSessionAsync(
                session.Id, type, _currentUser.UserId, reason?.Trim(), now, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict, "This picking session was just released by another user.");
            }

            // Thả claim không xóa tiến độ: scan đã được backend xác nhận vẫn
            // giữ nguyên, người sau tiếp tục từ số đã quét (OQ-06).
            var scanned = await _guard.GetScannedTotalsAsync(requestId, innerCt);

            if (scanned.Count > 0 && request.FulfillmentStatus == PickOrderFulfillment.Picking)
            {
                await _requests.ChangeFulfillmentStatusAsync(
                    requestId, PickOrderFulfillment.Picking, PickOrderFulfillment.PartiallyIssued,
                    null, null, null, now, innerCt);
            }
            else if (scanned.Count == 0 && request.FulfillmentStatus == PickOrderFulfillment.Picking)
            {
                await _requests.ChangeFulfillmentStatusAsync(
                    requestId, PickOrderFulfillment.Picking, PickOrderFulfillment.NotStarted,
                    null, null, null, now, innerCt);
            }

            await AuditSessionAsync(
                force ? AuditActions.PickingForceRelease : AuditActions.PickingRelease,
                session, request,
                force
                    ? $"Force-released picking session for {request.RequestNumber}: {reason?.Trim()}"
                    : $"Released picking session for {request.RequestNumber}",
                innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await _board.BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>
    /// Thu hồi các phiên quá hạn (OQ-06). Job nền gọi; trả về số phiên đã thu.
    /// </summary>
    public async Task<int> ReapExpiredSessionsAsync(int batchSize, CancellationToken ct = default)
    {
        var now      = _clock.UtcNow;
        var expired  = await _picking.GetExpiredSessionsAsync(now, batchSize, ct);
        var released = 0;

        foreach (var session in expired)
        {
            // Mỗi phiên một transaction: một phiên hỏng không được kéo theo cả mẻ.
            try
            {
                await _uow.ExecuteInTransactionAsync(async innerCt =>
                {
                    var affected = await _picking.ReleaseSessionAsync(
                        session.Id, PickingReleaseTypes.AutoReleased, null,
                        $"No activity for {FormatMinutes(now - session.ExpiresAt)}", now, innerCt);

                    if (affected > 0)
                    {
                        // Ghi dưới tên người đang giữ chứ không phải "hệ thống":
                        // dòng audit này nói về phiên của họ, và người đọc log
                        // cần thấy ngay ai bị thu hồi.
                        await _audit.LogAsAsync(
                            session.ClaimedByUserId, session.ClaimedByUserName ?? "system",
                            AuditActions.PickingAutoRelease, AuditEntityTypes.PickingSession, session.Id,
                            description: $"Auto-released expired picking session for {session.RequestNumber} "
                                         + $"(expired {session.ExpiresAt:dd/MM/yyyy HH:mm} UTC)",
                            cancellationToken: innerCt);
                    }

                    return affected;
                }, cancellationToken: ct) ;

                released++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thu hồi được phiên lấy hàng {SessionId}.", session.Id);
            }
        }

        if (released > 0)
        {
            _logger.LogInformation("Đã tự thu hồi {Count} phiên lấy hàng quá hạn.", released);
        }

        return released;
    }

    private static void EnsurePickable(PickOrder request)
    {
        // spec 7.2 bước 4: chỉ yêu cầu đã qua GPS mới được lấy hàng.
        if (request.ApprovalStatus != PickOrderApproval.GpsApproved)
        {
            throw new BusinessRuleException(
                    WarehouseErrors.RequestNotPickable,
                    $"Issue request {request.RequestNumber} has not been approved by GPS and cannot be picked yet.")
                .With("approvalStatus", request.ApprovalStatus);
        }

        if (request.FulfillmentStatus == PickOrderFulfillment.Completed)
        {
            throw new BusinessRuleException(
                WarehouseErrors.AlreadyIssued, $"Issue request {request.RequestNumber} has already been fully issued.");
        }
    }

    private Task AuditSessionAsync(
        string action, PickingSession session, PickOrder request, string description, CancellationToken ct) =>
        _audit.LogAsync(
            action, AuditEntityTypes.PickingSession, session.Id,
            newValue: new { request.RequestNumber, session.ClaimedByUserId, session.ExpiresAt },
            description: description,
            cancellationToken: ct);

    private static string FormatMinutes(TimeSpan elapsed) =>
        elapsed.TotalMinutes < 1 ? "less than a minute" : $"{elapsed.TotalMinutes:N0} minute(s)";
}
