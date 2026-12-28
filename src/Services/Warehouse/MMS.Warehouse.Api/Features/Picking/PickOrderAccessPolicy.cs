namespace MMS.Warehouse.Features.Picking;

/// <summary>
/// Ai được xem lệnh lấy hàng. Lệnh chỉ có sau khi GPS duyệt nên các luật về
/// phiếu nháp hay chờ duyệt nằm hết ở Requisition; ở đây chỉ còn phạm vi
/// Leader và người yêu cầu.
/// </summary>
public sealed class PickOrderAccessPolicy(ICurrentUser currentUser, IUnitOfWork uow)
{
    private static readonly string[] FullReaders =
    [
        RoleCodes.Admin, RoleCodes.Accounting, RoleCodes.Pm, RoleCodes.WarehouseManager,
        RoleCodes.Buyer, RoleCodes.Viewer, RoleCodes.Gps
    ];

    public async Task EnsureCanReadAsync(PickOrder order, CancellationToken ct = default)
    {
        if (order.RequesterUserId == currentUser.UserId || FullReaders.Any(currentUser.IsInRole))
        {
            return;
        }

        if (currentUser.IsInRole(RoleCodes.Leader))
        {
            if (order.AssignedLeaderUserId is not null
                && (order.AssignedLeaderUserId == currentUser.UserId || order.BackupLeaderUserId == currentUser.UserId))
            {
                return;
            }

            // Phòng ban đọc từ bản sao, không từ token: chuyển phòng phải có hiệu lực ngay.
            var departmentId = await uow.QueryFirstOrDefaultAsync<int?>(
                "SELECT DepartmentId FROM dbo.UserReplicas WHERE Id = @UserId;", new { currentUser.UserId }, ct);

            if (departmentId != order.DepartmentId)
            {
                throw new ForbiddenException(
                    WarehouseErrors.DepartmentMismatch,
                    "This request belongs to another department and you do not have permission to view it.");
            }

            if (order.AssignedLeaderUserId is not null)
            {
                throw new ForbiddenException(
                    ErrorCodes.Forbidden, "This request falls under another approver's scope.");
            }

            return;
        }

        if (currentUser.IsInRole(RoleCodes.WarehouseStaff))
        {
            if (order.ApprovalStatus != PickOrderApproval.GpsApproved)
            {
                throw new ForbiddenException(
                    ErrorCodes.Forbidden, "Warehouse staff can only view GPS-approved issue requests.");
            }

            return;
        }

        throw currentUser.IsInRole(RoleCodes.Requester)
            ? new ForbiddenException(WarehouseErrors.NotRequestOwner, "You can only view issue requests that you created.")
            : new ForbiddenException(ErrorCodes.Forbidden, "You do not have permission to view this issue request.");
    }
}
