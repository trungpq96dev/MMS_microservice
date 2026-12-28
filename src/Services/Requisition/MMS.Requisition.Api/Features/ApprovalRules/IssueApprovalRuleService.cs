using System.Globalization;

namespace MMS.Requisition.Features.ApprovalRules;

/// <summary>
/// Quản trị Ma trận phân quyền duyệt xuất kho (IssueApprovalRules).
/// Bảng này quyết định:
///   1. Ai là Sếp duyệt Cấp 1 (Leader), Duyệt dự phòng (Backup) và GPS phụ trách cho từng User / Chức vụ / Phòng ban.
///   2. Địa chỉ Email &amp; SĐT chính xác để hệ thống gửi email thông báo khi Submit / Approve / Reject.
/// </summary>
public sealed class IssueApprovalRuleService
{
    private readonly IIssueApprovalRuleRepository _rules;
    private readonly IUserRepository              _users;
    private readonly IDepartmentRepository        _departments;
    private readonly IAuditService                _audit;
    private readonly IUnitOfWork                  _uow;
    private readonly ICurrentUser                 _currentUser;
    private readonly IMasterExcelCodec            _codec;
    private readonly IDateTimeProvider            _clock;

    public IssueApprovalRuleService(
        IIssueApprovalRuleRepository rules,
        IUserRepository users,
        IDepartmentRepository departments,
        IAuditService audit,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IMasterExcelCodec codec,
        IDateTimeProvider clock)
    {
        _rules       = rules;
        _users       = users;
        _departments = departments;
        _audit       = audit;
        _uow         = uow;
        _currentUser = currentUser;
        _codec       = codec;
        _clock       = clock;
    }

    public Task<IReadOnlyList<IssueApprovalRuleDto>> SearchAsync(
        IssueApprovalRuleFilter? filter = null,
        CancellationToken ct = default) =>
        _rules.SearchAsync(filter, ct);

    /// <summary>
    /// Xuất đúng những dòng đang hiện trên màn hình ra Excel: cùng bộ lọc cột,
    /// nên file tải về khớp với cái người dùng vừa nhìn. Mỗi cột trên bảng là
    /// một cột trong file, không gộp tên với email như ô hiển thị.
    /// </summary>
    public async Task<MasterExcelExportResult> ExportAsync(
        IssueApprovalRuleFilter? filter = null, CancellationToken ct = default)
    {
        var rules = await _rules.SearchAsync(filter, ct);
        var stamp = _clock.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        string[] headers =
        [
            "RuleName", "Scope", "Priority", "DepartmentCode", "DepartmentName",
            "RequesterUserName", "RequesterFullName", "RequesterJobTitle",
            "RequesterEmail", "RequesterPhone",
            "LeaderUserName", "LeaderFullName", "LeaderEmail", "LeaderPhone",
            "BackupUserName", "BackupFullName", "BackupEmail", "BackupPhone",
            "GpsUserName", "GpsFullName", "GpsEmail", "GpsPhone",
            "CcEmails", "IsActive", "Note",
        ];

        var rows = rules.Select(r => (IReadOnlyList<object?>)
        [
            r.RuleName, ScopeOf(r), r.Priority, r.DepartmentCode, r.DepartmentName,
            r.RequesterUserName, r.RequesterFullName, r.RequesterJobTitle,
            r.RequesterEmail, r.RequesterPhone,
            r.LeaderUserName, r.LeaderFullName, r.LeaderEmail, r.LeaderPhone,
            r.BackupLeaderUserName, r.BackupLeaderFullName, r.BackupLeaderEmail, r.BackupLeaderPhone,
            r.GpsUserName, r.GpsFullName, r.GpsEmail, r.GpsPhone,
            r.CcEmails, r.IsActive, r.Note,
        ]).ToList();

        var bytes = _codec.WriteWorkbook("ApprovalMatrix", headers, rows);

        return new MasterExcelExportResult(
            bytes,
            $"issue_approval_matrix_{stamp}.xlsx",
            MasterExcelExportResult.XlsxContentType);
    }

    /// <summary>Phạm vi của một dòng, đúng nhãn mà màn hình hiển thị.</summary>
    public static string ScopeOf(IssueApprovalRuleDto rule) =>
        rule.RequesterUserId is not null     ? "Specific User"
        : rule.RequesterJobTitle is not null ? "Department + Job Title"
        :                                      "Department Default";

    /// <summary>
    /// Tra cứu người duyệt tương ứng với một người yêu cầu theo thứ tự ưu tiên:
    ///   (1) Quy tắc đích danh User -> (2) Phòng ban + Chức vụ -> (3) Phòng ban mặc định -> (4) Trưởng phòng (Departments.ManagerUserId).
    /// </summary>
    public async Task<ResolvedApproverDto> ResolveForUserAsync(int userId, CancellationToken ct = default)
    {
        var rule = await _rules.ResolveForUserAsync(userId, ct);
        if (rule is not null)
        {
            return new ResolvedApproverDto(
                rule.Id,
                rule.RuleName,
                rule.LeaderApproverUserId,
                rule.LeaderUserName,
                rule.LeaderFullName,
                rule.LeaderEmail,
                rule.LeaderPhone,
                rule.BackupLeaderUserId,
                rule.BackupLeaderUserName,
                rule.BackupLeaderFullName,
                rule.BackupLeaderEmail,
                rule.BackupLeaderPhone,
                rule.GpsApproverUserId,
                rule.GpsUserName,
                rule.GpsFullName,
                rule.GpsEmail,
                rule.GpsPhone,
                rule.CcEmails,
                Source: "ApprovalMatrix");
        }

        // Fallback (sơ đồ v2.2 §4-B): Leader đang hoạt động đầu tiên của phòng ban người
        // tạo. Trưởng phòng (Departments.ManagerUserId) được ưu tiên nếu chính họ là một
        // Leader đang hoạt động của phòng đó; một trưởng phòng không giữ vai Leader thì
        // không duyệt được (policy chặn), nên không chọn.
        var requester = await _users.GetByIdAsync(userId, ct);
        if (requester?.DepartmentId is int deptId)
        {
            var leaders = await _users.GetActiveIdsByRoleAsync(RoleCodes.Leader, deptId, ct);
            if (leaders.Count > 0)
            {
                var dept     = await _departments.GetByIdAsync(deptId, ct);
                var chosen   = dept?.ManagerUserId is int manager && leaders.Contains(manager) ? manager : leaders[0];
                var leader   = await _users.GetByIdAsync(chosen, ct);
                if (leader is not null && leader.IsActive)
                {
                    return new ResolvedApproverDto(
                        null, null,
                        leader.Id, leader.UserName, leader.FullName, leader.Email, leader.PhoneNumber,
                        null, null, null, null, null,
                        null, null, null, null, null,
                        null,
                        Source: leader.Id == dept?.ManagerUserId ? "DepartmentManager" : "DepartmentLeader");
                }
            }
        }

        return new ResolvedApproverDto(
            null, null,
            null, null, null, null, null,
            null, null, null, null, null,
            null, null, null, null, null,
            null,
            Source: "Unassigned");
    }

    public async Task<IssueApprovalRuleDto> CreateAsync(
        SaveIssueApprovalRuleRequest request, CancellationToken ct = default)
    {
        var normalized = await ValidateAndNormalizeAsync(request, ct);

        var id = await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var newId = await _rules.InsertAsync(normalized, _currentUser.UserId, innerCt);
            await _audit.LogAsync(AuditActions.Create, "IssueApprovalRule", newId,
                newValue: new
                {
                    normalized.RuleName,
                    normalized.DepartmentId,
                    normalized.RequesterUserId,
                    normalized.RequesterJobTitle,
                    normalized.LeaderApproverUserId,
                    normalized.LeaderEmail,
                    normalized.LeaderPhone,
                    normalized.BackupLeaderUserId,
                    normalized.GpsApproverUserId,
                    normalized.CcEmails
                },
                description: $"Created approval rule: {normalized.RuleName}",
                cancellationToken: innerCt);
            return newId;
        }, cancellationToken: ct);

        var list = await _rules.SearchAsync(ct: ct);
        return list.First(r => r.Id == id);
    }

    public async Task<IssueApprovalRuleDto> UpdateAsync(
        int id, SaveIssueApprovalRuleRequest request, CancellationToken ct = default)
    {
        var existing = (await _rules.SearchAsync(ct: ct)).FirstOrDefault(r => r.Id == id)
                       ?? throw new NotFoundException("approval rule", id);

        var normalized = await ValidateAndNormalizeAsync(request, ct);

        await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var affected = await _rules.UpdateAsync(id, normalized, _currentUser.UserId, innerCt);
            if (affected == 0)
            {
                throw new NotFoundException("approval rule", id);
            }

            await _audit.LogAsync(AuditActions.Update, "IssueApprovalRule", id,
                oldValue: new { existing.RuleName, existing.LeaderApproverUserId, existing.LeaderEmail, existing.LeaderPhone, existing.IsActive },
                newValue: new { normalized.RuleName, normalized.LeaderApproverUserId, normalized.LeaderEmail, normalized.LeaderPhone, normalized.IsActive },
                description: $"Updated approval rule: {normalized.RuleName}",
                cancellationToken: innerCt);
            return affected;
        }, cancellationToken: ct);

        var list = await _rules.SearchAsync(ct: ct);
        return list.First(r => r.Id == id);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var existing = (await _rules.SearchAsync(ct: ct)).FirstOrDefault(r => r.Id == id)
                       ?? throw new NotFoundException("approval rule", id);

        await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var affected = await _rules.DeleteAsync(id, innerCt);
            if (affected == 0)
            {
                throw new NotFoundException("approval rule", id);
            }

            await _audit.LogAsync(AuditActions.Delete, "IssueApprovalRule", id,
                oldValue: new { existing.RuleName, existing.LeaderApproverUserId },
                description: $"Deleted approval rule: {existing.RuleName}",
                cancellationToken: innerCt);
            return affected;
        }, cancellationToken: ct);
    }

    private async Task<SaveIssueApprovalRuleRequest> ValidateAndNormalizeAsync(
        SaveIssueApprovalRuleRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RuleName))
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Rule name cannot be empty.");
        }

        if (request.DepartmentId is null && request.RequesterUserId is null)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                "At least a Department or a specific Requester must be selected for the approval rule.");
        }

        var deptId = request.DepartmentId;
        if (request.RequesterUserId is int reqId)
        {
            var reqUser = await _users.GetByIdAsync(reqId, ct)
                          ?? throw new NotFoundException(AuditEntityTypes.User, reqId);
            deptId ??= reqUser.DepartmentId;
        }

        if (deptId is int dId)
        {
            _ = await _departments.GetByIdAsync(dId, ct)
                ?? throw new NotFoundException(AuditEntityTypes.Department, dId);
        }

        var leader = await _users.GetByIdAsync(request.LeaderApproverUserId, ct)
                     ?? throw new NotFoundException(AuditEntityTypes.User, request.LeaderApproverUserId);

        var leaderEmail = CleanOrFallback(request.LeaderEmail, leader.Email);
        var leaderPhone = CleanOrFallback(request.LeaderPhone, leader.PhoneNumber);

        if (string.IsNullOrWhiteSpace(leaderEmail))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Level 1 Approver ({leader.FullName}) must have an email address to receive system notifications.");
        }

        if (string.IsNullOrWhiteSpace(leaderPhone))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Level 1 Approver ({leader.FullName}) must have a contact phone number.");
        }

        string? backupEmail = null;
        string? backupPhone = null;
        if (request.BackupLeaderUserId is int backupId)
        {
            if (backupId == request.LeaderApproverUserId)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed,
                    "Backup approver cannot be the same as the primary Level 1 approver.");
            }

            var backup = await _users.GetByIdAsync(backupId, ct)
                         ?? throw new NotFoundException(AuditEntityTypes.User, backupId);
            backupEmail = CleanOrFallback(request.BackupLeaderEmail, backup.Email);
            backupPhone = CleanOrFallback(request.BackupLeaderPhone, backup.PhoneNumber);
        }

        string? gpsEmail = null;
        string? gpsPhone = null;
        if (request.GpsApproverUserId is int gpsId)
        {
            var gps = await _users.GetByIdAsync(gpsId, ct)
                      ?? throw new NotFoundException(AuditEntityTypes.User, gpsId);
            gpsEmail = CleanOrFallback(request.GpsEmail, gps.Email);
            gpsPhone = CleanOrFallback(request.GpsPhone, gps.PhoneNumber);
        }

        return request with
        {
            RuleName          = request.RuleName.Trim(),
            DepartmentId      = deptId,
            RequesterJobTitle = Clean(request.RequesterJobTitle),
            LeaderEmail       = leaderEmail,
            LeaderPhone       = leaderPhone,
            BackupLeaderEmail = backupEmail,
            BackupLeaderPhone = backupPhone,
            GpsEmail          = gpsEmail,
            GpsPhone          = gpsPhone,
            CcEmails          = Clean(request.CcEmails),
            Priority          = request.Priority <= 0 ? 100 : request.Priority,
            Note              = Clean(request.Note)
        };
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? CleanOrFallback(string? value, string? fallback) =>
        Clean(value) ?? Clean(fallback);
}
