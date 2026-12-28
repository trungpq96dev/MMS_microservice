namespace MMS.Requisition.Features.ApprovalRules;

/// <summary>Kho dữ liệu Ma trận phân quyền duyệt xuất kho (dbo.IssueApprovalRules).</summary>
public interface IIssueApprovalRuleRepository
{
    Task<IReadOnlyList<IssueApprovalRuleDto>> SearchAsync(
        IssueApprovalRuleFilter? filter = null,
        CancellationToken ct = default);

    Task<IssueApprovalRuleDto?> ResolveForUserAsync(int userId, CancellationToken ct = default);

    Task<int> InsertAsync(SaveIssueApprovalRuleRequest request, int? createdBy, CancellationToken ct = default);

    Task<int> UpdateAsync(int id, SaveIssueApprovalRuleRequest request, int? updatedBy, CancellationToken ct = default);

    Task<int> DeleteAsync(int id, CancellationToken ct = default);
}
