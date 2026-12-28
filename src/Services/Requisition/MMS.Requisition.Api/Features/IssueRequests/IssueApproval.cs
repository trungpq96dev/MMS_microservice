namespace MMS.Requisition.Features.IssueRequests;

/// <summary>
/// Một lượt phê duyệt (bảng dbo.IssueApprovals, spec 5.4).
/// Chỉ thêm, không sửa, không xóa: lịch sử cũ không được ghi đè.
/// </summary>
public sealed class IssueApproval
{
    public int     Id { get; set; }
    public int     IssueRequestId { get; set; }

    /// <summary>Leader hoặc GPS, xem <see cref="ApprovalLevels"/>.</summary>
    public string  ApprovalLevel { get; set; } = string.Empty;

    public int     ApproverUserId { get; set; }

    /// <summary>Tên chụp lại lúc duyệt, đổi tên người dùng về sau không làm sai lịch sử.</summary>
    public string  ApproverUserName { get; set; } = string.Empty;

    /// <summary>Approved hoặc Rejected, xem <see cref="ApprovalDecisions"/>.</summary>
    public string  Decision { get; set; } = string.Empty;

    public string? Comment { get; set; }
    public string? DeviceId { get; set; }
    public string? IPAddress { get; set; }
    public DateTime CreatedAt { get; set; }
}
