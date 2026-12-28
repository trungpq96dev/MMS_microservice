namespace MMS.Requisition.Common;

/// <summary>
/// Policy Requisition dùng, và quyền trong DB mở được từng policy: có một quyền trong
/// danh sách là đủ. Admin đổi quyền của role trên màn Roles, không sửa code.
/// </summary>
public static class Policies
{
    public const string ApprovalMatrixRead = "ApprovalMatrix.View";
    public const string ApprovalMatrixWrite = "ApprovalMatrix.Update";
    public const string BudgetRead         = "Budget.Read";
    public const string BudgetAdjust       = "Budget.Adjust";
    public const string RequestCreate      = "Request.Create";
    public const string RequestRead        = "Request.Read";
    public const string ApproveLeader      = "Approval.Leader";
    public const string ApproveGps         = "Approval.GPS";

    public static readonly PolicyPermissionMap Permissions = new(
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [ApprovalMatrixRead] = ["ApprovalMatrix.View"],
            [ApprovalMatrixWrite] = ["ApprovalMatrix.Create", "ApprovalMatrix.Update", "ApprovalMatrix.Delete"],
            [BudgetRead]         = ["Budgets.View"],
            [BudgetAdjust]       = ["Budgets.Adjust"],
            [RequestCreate]      = ["IssueRequests.Create"],
            [RequestRead]        = ["IssueRequests.View", "InboundRequests.View"],
            [ApproveLeader]      = ["Approvals.Leader"],
            [ApproveGps]         = ["Approvals.GPS"],
        });
}
