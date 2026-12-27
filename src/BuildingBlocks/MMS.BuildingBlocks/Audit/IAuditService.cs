namespace MMS.BuildingBlocks;

/// <summary>
/// Ghi audit log từ Backend (spec 13.2: không tin audit do Frontend gửi).
/// Ghi trong cùng transaction với nghiệp vụ nên rollback thì audit cũng rollback (QĐ-09).
/// </summary>
public interface IAuditService
{
    Task LogAsync(
        string action,
        string entityType,
        object? entityId = null,
        object? oldValue = null,
        object? newValue = null,
        string? description = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ghi audit với danh tính chỉ định thay vì lấy từ request hiện tại.
    /// Cần cho login và refresh token: lúc đó request chưa mang JWT nên
    /// ICurrentUser còn rỗng, nhưng audit vẫn phải nêu rõ ai đã đăng nhập.
    /// </summary>
    Task LogAsAsync(
        int userId,
        string userName,
        string action,
        string entityType,
        object? entityId = null,
        string? description = null,
        CancellationToken cancellationToken = default);

    /// <summary>Ghi audit cho thao tác không có user đăng nhập (job nền, login thất bại).</summary>
    Task LogAnonymousAsync(
        string action,
        string entityType,
        object? entityId = null,
        string? description = null,
        CancellationToken cancellationToken = default);
}
