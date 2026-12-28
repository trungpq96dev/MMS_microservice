namespace MMS.Requisition.Features.IssueRequests;

/// <summary>
/// Ai được xem một yêu cầu xuất.
///
/// Luật này từng nằm private trong <see cref="IssueRequestService"/>, nên màn
/// lấy hàng — vào thẳng phiếu qua <c>/api/picking/{requestId}</c> — không đi
/// qua nó: ai có quyền <c>IssueRequests.View</c> là đọc được bảng lấy hàng của
/// phòng khác, kèm vật tư, số lượng và lý do xin (C20). Tách ra đây để cả hai
/// đường vào cùng hỏi một chỗ.
/// </summary>
public sealed class IssueRequestAccessPolicy
{
    private static readonly string[] GpsVisibleStatuses =
    [
        ApprovalStatuses.LeaderApproved,
        ApprovalStatuses.GpsApproved,
        ApprovalStatuses.GpsRejected,
        ApprovalStatuses.CancelRequested,
    ];

    private readonly ICurrentUser                 _currentUser;
    private readonly IUserRepository              _users;
    private readonly IIssueApprovalRuleRepository _approvalRules;

    public IssueRequestAccessPolicy(
        ICurrentUser currentUser,
        IUserRepository users,
        IIssueApprovalRuleRepository approvalRules)
    {
        _currentUser   = currentUser;
        _users         = users;
        _approvalRules = approvalRules;
    }

    /// <summary>
    /// Ném <see cref="ForbiddenException"/> nếu người đang đăng nhập không
    /// được xem yêu cầu này.
    /// </summary>
    public async Task EnsureCanReadAsync(IssueRequest request, CancellationToken ct = default)
    {
        if (_currentUser.IsInRole(RoleCodes.Admin))
        {
            return;
        }

        // Người tạo luôn xem được yêu cầu do chính mình tạo (kể cả khi kiêm nhiều vai trò).
        if (request.RequesterUserId == _currentUser.UserId)
        {
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Accounting)
            || _currentUser.IsInRole(RoleCodes.Pm)
            || _currentUser.IsInRole(RoleCodes.WarehouseManager)
            || _currentUser.IsInRole(RoleCodes.Buyer)
            || _currentUser.IsInRole(RoleCodes.Viewer))
        {
            if (request.ApprovalStatus == ApprovalStatuses.Draft)
            {
                throw new ForbiddenException(
                    ErrorCodes.Forbidden, "You do not have permission to view draft issue requests.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Gps))
        {
            if (!GpsVisibleStatuses.Contains(request.ApprovalStatus))
            {
                throw new ForbiddenException(
                    ErrorCodes.Forbidden,
                    "GPS can only view issue requests that have been approved by a Leader.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Leader))
        {
            if (request.ApprovalStatus == ApprovalStatuses.Draft)
            {
                throw new ForbiddenException(
                    ErrorCodes.Forbidden, "You do not have permission to view unsubmitted drafts.");
            }

            var approver = await _users.GetByIdAsync(_currentUser.UserId ?? 0, ct);
            if (request.AssignedLeaderUserId.HasValue)
            {
                if (approver is not null && request.AssignedLeaderUserId.Value == approver.Id)
                {
                    return;
                }

                var rule = await _approvalRules.ResolveForUserAsync(request.RequesterUserId, ct);
                if (approver is not null && rule?.BackupLeaderUserId == approver.Id)
                {
                    return;
                }

                if (approver?.DepartmentId is null || approver.DepartmentId.Value != request.DepartmentId)
                {
                    throw new ForbiddenException(
                        RequisitionErrors.DepartmentMismatch,
                        "This request belongs to another department and you do not have permission to view it.");
                }

                throw new ForbiddenException(
                    ErrorCodes.Forbidden,
                    "This request falls under another approver's scope.");
            }

            if (approver?.DepartmentId is null || approver.DepartmentId.Value != request.DepartmentId)
            {
                throw new ForbiddenException(
                    RequisitionErrors.DepartmentMismatch,
                    "This request belongs to another department and you do not have permission to view it.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.WarehouseStaff))
        {
            if (request.ApprovalStatus is not (ApprovalStatuses.GpsApproved or ApprovalStatuses.CancelRequested))
            {
                throw new ForbiddenException(
                    ErrorCodes.Forbidden,
                    "Warehouse staff can only view GPS-approved issue requests.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Requester))
        {
            if (request.RequesterUserId != _currentUser.UserId)
            {
                throw new ForbiddenException(
                    RequisitionErrors.NotRequestOwner,
                    "You can only view issue requests that you created.");
            }
            return;
        }

        throw new ForbiddenException(
            ErrorCodes.Forbidden, "You do not have permission to view this issue request.");
    }
}
