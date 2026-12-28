namespace MMS.Requisition.Features.ApprovalRules;

public sealed class IssueApprovalRuleRepository : IIssueApprovalRuleRepository
{
    private readonly IUnitOfWork _uow;

    public IssueApprovalRuleRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<IReadOnlyList<IssueApprovalRuleDto>> SearchAsync(
        IssueApprovalRuleFilter? filter = null,
        CancellationToken ct = default)
    {
        var f = filter ?? new IssueApprovalRuleFilter();

        var rows = await _uow.QuerySpAsync<IssueApprovalRuleDto>(
            "dbo.usp_IssueApprovalRules_Search",
            new
            {
                f.DepartmentId,
                f.LeaderApproverUserId,
                f.IsActive,
                f.RuleName,
                f.Scope,
                f.Requester,
                f.RequesterEmail,
                f.RequesterPhone,
                f.Leader,
                f.LeaderEmail,
                f.LeaderPhone,
                f.Backup,
                f.BackupEmail,
                f.BackupPhone,
                f.Gps,
                f.GpsEmail,
                f.GpsPhone,
                f.Cc,
            }, ct);
        return rows.ToList();
    }

    public Task<IssueApprovalRuleDto?> ResolveForUserAsync(int userId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<IssueApprovalRuleDto>(
            "dbo.usp_IssueApprovalRules_ResolveForUser",
            new { UserId = userId }, ct);

    public Task<int> InsertAsync(SaveIssueApprovalRuleRequest request, int? createdBy, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueApprovalRules_Insert",
            new
            {
                request.RuleName,
                request.DepartmentId,
                request.RequesterUserId,
                request.RequesterJobTitle,
                request.LeaderApproverUserId,
                request.LeaderEmail,
                request.LeaderPhone,
                request.BackupLeaderUserId,
                request.BackupLeaderEmail,
                request.BackupLeaderPhone,
                request.GpsApproverUserId,
                request.GpsEmail,
                request.GpsPhone,
                request.CcEmails,
                request.Priority,
                request.IsActive,
                request.Note,
                CreatedBy = createdBy
            }, ct);

    public Task<int> UpdateAsync(int id, SaveIssueApprovalRuleRequest request, int? updatedBy, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueApprovalRules_Update",
            new
            {
                Id = id,
                request.RuleName,
                request.DepartmentId,
                request.RequesterUserId,
                request.RequesterJobTitle,
                request.LeaderApproverUserId,
                request.LeaderEmail,
                request.LeaderPhone,
                request.BackupLeaderUserId,
                request.BackupLeaderEmail,
                request.BackupLeaderPhone,
                request.GpsApproverUserId,
                request.GpsEmail,
                request.GpsPhone,
                request.CcEmails,
                request.Priority,
                request.IsActive,
                request.Note,
                UpdatedBy = updatedBy
            }, ct);

    public Task<int> DeleteAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueApprovalRules_Delete",
            new { Id = id }, ct);
}
