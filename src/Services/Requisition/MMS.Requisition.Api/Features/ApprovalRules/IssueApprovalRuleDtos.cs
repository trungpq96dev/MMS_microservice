namespace MMS.Requisition.Features.ApprovalRules;

/// <summary>Một quy tắc trong Ma trận phân quyền duyệt xuất kho (kèm đầy đủ Email &amp; SĐT để gửi thông báo).</summary>
public sealed record IssueApprovalRuleDto(
    int Id,
    string RuleName,
    int? DepartmentId,
    string? DepartmentCode,
    string? DepartmentName,
    int? RequesterUserId,
    string? RequesterUserName,
    string? RequesterFullName,
    string? RequesterEmail,
    string? RequesterPhone,
    string? RequesterJobTitle,
    int LeaderApproverUserId,
    string LeaderUserName,
    string LeaderFullName,
    string? LeaderEmail,
    string? LeaderPhone,
    int? BackupLeaderUserId,
    string? BackupLeaderUserName,
    string? BackupLeaderFullName,
    string? BackupLeaderEmail,
    string? BackupLeaderPhone,
    int? GpsApproverUserId,
    string? GpsUserName,
    string? GpsFullName,
    string? GpsEmail,
    string? GpsPhone,
    string? CcEmails,
    int Priority,
    bool IsActive,
    string? Note,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

/// <summary>
/// Điều kiện lọc của màn Ma trận duyệt: mỗi ô là một cột trên bảng, không phải
/// một ô tìm kiếm gộp. Người quản trị hỏi "ai duyệt cho phòng Sản xuất" hay
/// "dòng nào thiếu email của sếp", và câu hỏi đó thuộc về một cột cụ thể.
/// </summary>
public sealed class IssueApprovalRuleFilter
{
    // Lớp (không phải record có tham số) vì ASP.NET Core dựng tham số [FromQuery]
    // bằng constructor rỗng rồi gán từng thuộc tính.
    public int? DepartmentId { get; set; }
    public int? LeaderApproverUserId { get; set; }
    public bool? IsActive { get; set; }
    public string? RuleName { get; set; }
    public string? Scope { get; set; }
    public string? Requester { get; set; }
    public string? RequesterEmail { get; set; }
    public string? RequesterPhone { get; set; }
    public string? Leader { get; set; }
    public string? LeaderEmail { get; set; }
    public string? LeaderPhone { get; set; }
    public string? Backup { get; set; }
    public string? BackupEmail { get; set; }
    public string? BackupPhone { get; set; }
    public string? Gps { get; set; }
    public string? GpsEmail { get; set; }
    public string? GpsPhone { get; set; }
    public string? Cc { get; set; }
}

/// <summary>Tạo mới hoặc cập nhật quy tắc phân quyền duyệt xuất kho.</summary>
public sealed record SaveIssueApprovalRuleRequest(
    string RuleName,
    int? DepartmentId,
    int? RequesterUserId,
    string? RequesterJobTitle,
    int LeaderApproverUserId,
    string? LeaderEmail,
    string? LeaderPhone,
    int? BackupLeaderUserId,
    string? BackupLeaderEmail,
    string? BackupLeaderPhone,
    int? GpsApproverUserId,
    string? GpsEmail,
    string? GpsPhone,
    string? CcEmails,
    int Priority = 100,
    bool IsActive = true,
    string? Note = null);

/// <summary>Kết quả tra cứu cấp duyệt cho một người yêu cầu (dùng ở màn Tạo yêu cầu xuất &amp; luồng gửi mail).</summary>
public sealed record ResolvedApproverDto(
    int? RuleId,
    string? RuleName,
    int? LeaderApproverUserId,
    string? LeaderUserName,
    string? LeaderFullName,
    string? LeaderEmail,
    string? LeaderPhone,
    int? BackupLeaderUserId,
    string? BackupLeaderUserName,
    string? BackupLeaderFullName,
    string? BackupLeaderEmail,
    string? BackupLeaderPhone,
    int? GpsApproverUserId,
    string? GpsUserName,
    string? GpsFullName,
    string? GpsEmail,
    string? GpsPhone,
    string? CcEmails,
    string Source);
