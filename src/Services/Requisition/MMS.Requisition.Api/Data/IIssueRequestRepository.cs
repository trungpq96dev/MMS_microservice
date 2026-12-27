namespace MMS.Requisition;

public interface IIssueRequestRepository
{
    Task<PagedResult<IssueRequest>> SearchAsync(
        PagedQuery query,
        IssueRequestFilter filter,
        CancellationToken ct = default);

    /// <summary>Đọc header kèm dòng chi tiết và lịch sử phê duyệt.</summary>
    Task<IssueRequest?> GetByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Tra theo số chứng từ — chính là nội dung Request QR (spec 6.1).</summary>
    Task<IssueRequest?> GetByNumberAsync(string requestNumber, CancellationToken ct = default);

    /// <summary>
    /// Đọc header và giữ khóa ghi tới hết transaction.
    /// Dùng ở mọi thao tác đổi trạng thái để hai người cùng approve không cùng
    /// đọc thấy trạng thái cũ (spec 19.2).
    /// </summary>
    Task<IssueRequest?> GetForUpdateAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<IssueRequestDetail>> GetDetailsAsync(int requestId, CancellationToken ct = default);

    Task<int> InsertAsync(IssueRequest request, CancellationToken ct = default);

    Task<int> InsertDetailAsync(IssueRequestDetail detail, CancellationToken ct = default);

    /// <summary>
    /// Chụp người duyệt (Leader / GPS) lên phiếu lúc Submit theo Approval Matrix (sơ đồ v2.2 §4-B).
    /// Chỉ áp dụng cho phiếu đang Draft; trả về số dòng cập nhật.
    /// </summary>
    Task<int> AssignApproversAsync(int id, int? leaderUserId, int? gpsUserId, CancellationToken ct = default);

    Task<int> DeleteDetailsAsync(int requestId, CancellationToken ct = default);

    Task<int> DeleteDraftAsync(int requestId, CancellationToken ct = default);

    /// <summary>Cập nhật phần sửa được của bản nháp. Trả về số dòng bị ảnh hưởng.</summary>
    Task<int> UpdateHeaderAsync(IssueRequest request, byte[] rowVersion, CancellationToken ct = default);

    /// <summary>
    /// Đổi trạng thái kèm điều kiện trạng thái hiện tại.
    /// Trả về 0 nếu request đã rời khỏi <paramref name="expectedApprovalStatus"/>,
    /// nghĩa là người khác vừa xử lý xong trước.
    /// </summary>
    Task<int> ChangeApprovalStatusAsync(
        int requestId,
        string expectedApprovalStatus,
        string newApprovalStatus,
        string? closingReason,
        DateTime now,
        CancellationToken ct = default);

    /// <summary>
    /// Đổi trạng thái lấy hàng kèm điều kiện trạng thái hiện tại. Trả 0 khi có
    /// người vừa đổi trước — cùng kỷ luật với ChangeApprovalStatusAsync.
    /// </summary>
    Task<int> ChangeFulfillmentStatusAsync(
        int requestId,
        string expectedFulfillmentStatus,
        string newFulfillmentStatus,
        decimal? issuedAmount,
        DateTime? completedAt,
        string? closingReason,
        DateTime now,
        CancellationToken ct = default);

    Task<int> InsertApprovalAsync(IssueApproval approval, CancellationToken ct = default);

    Task<IReadOnlyList<IssueApproval>> GetApprovalsAsync(int requestId, CancellationToken ct = default);

    /// <summary>Cấp số chứng từ kế tiếp, khóa dòng counter để không cấp trùng.</summary>
    /// <summary>Lý do xin hủy, hoặc lý do kho từ chối.</summary>
    Task SetCancelStateAsync(int id, string? reason, string? rejectedBecause, CancellationToken ct = default);

    /// <summary>Bỏ qua nếu event cũ hơn bản đang giữ hoặc phiếu đã hoàn tất.</summary>
    Task ApplyProgressAsync(int id, string fulfillmentStatus, long version, DateTime now, CancellationToken ct = default);

    Task<int> SetIssuedQuantityAsync(int requestId, int lineId, decimal quantity, DateTime now, CancellationToken ct = default);

    Task<string> NextRequestNumberAsync(DateTime now, CancellationToken ct = default);
}

/// <summary>Bộ lọc danh sách yêu cầu xuất.</summary>
public sealed class IssueRequestFilter
{
    public string? ApprovalStatus { get; set; }
    public string? FulfillmentStatus { get; set; }
    public int?    DepartmentId { get; set; }
    public int?      WarehouseId { get; set; }
    public int?      RequesterUserId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }

    // Lọc theo từng cột, thay cho một ô tìm kiếm gộp: ô gộp phải OR qua mọi
    // cột (kể cả EXISTS sang bảng chi tiết) nên càng nhiều dữ liệu càng chậm.
    public string? RequestNumber { get; set; }
    public string? Requester { get; set; }
    public string? Material { get; set; }

    /// <summary>Chỉ lấy request đang chờ cấp duyệt này (Leader hoặc GPS).</summary>
    public string? PendingForLevel { get; set; }

    /// <summary>
    /// Tập trạng thái phê duyệt mà người dùng hiện tại được phép nhìn thấy.
    /// Chỉ do <c>IssueRequestService</c> gán từ role ở server; mọi giá trị từ query string đều bị ghi đè.
    /// <c>null</c> nghĩa là không giới hạn trạng thái.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyCollection<string>? AllowedApprovalStatuses { get; set; }

    /// <summary>
    /// Người đang xem danh sách, chỉ gán ở server để người tạo luôn thấy các phiếu của chính mình
    /// (kể cả bản nháp) dù vai trò khác giới hạn trạng thái.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? ViewerUserId { get; set; }

    /// <summary>
    /// ID của Leader đang đăng nhập — chỉ gán ở server để lọc đúng các phiếu được phân công
    /// qua Ma trận phê duyệt (AssignedLeaderUserId hoặc BackupLeaderUserId).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? ApproverLeaderUserId { get; set; }
}
