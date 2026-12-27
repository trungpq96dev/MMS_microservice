namespace MMS.BuildingBlocks;

/// <summary>Không tìm thấy đối tượng -> HTTP 404.</summary>
public sealed class NotFoundException : DomainException
{
    /// <summary>
    /// Id nhận kiểu <see cref="int"/> chứ không phải <see cref="object"/> là có
    /// chủ đích. Khi nó còn là object, lời gọi quen tay
    /// <c>new NotFoundException(ErrorCodes.NotFound, "Không tìm thấy kho.")</c>
    /// vẫn biên dịch được và lặng lẽ rơi vào đây, sinh ra câu
    /// "Không tìm thấy NOT_FOUND với định danh 'Không tìm thấy kho.'".
    /// Thu hẹp kiểu biến nhầm lẫn đó thành lỗi biên dịch.
    /// </summary>
    public NotFoundException(string entityType, int id)
        : base(ErrorCodes.NotFound, $"Could not find {AuditEntityTypes.Label(entityType)} #{id}.", 404)
    {
        With("entityType", entityType);
        With("entityId", id);
    }

    /// <summary>Thông báo tự viết, dùng khi câu mặc định ở trên chưa đủ rõ.</summary>
    public NotFoundException(string message)
        : base(ErrorCodes.NotFound, message, 404) { }

    /// <summary>
    /// 404 mang mã nghiệp vụ riêng thay vì NOT_FOUND chung, để Frontend phân
    /// biệt được "chưa cấu hình" với "gõ sai id".
    /// </summary>
    public NotFoundException(string code, string message)
        : base(code, message, 404) { }
}
