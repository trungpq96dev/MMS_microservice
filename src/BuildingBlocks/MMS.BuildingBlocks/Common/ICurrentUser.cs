namespace MMS.BuildingBlocks;

/// <summary>
/// Thông tin người dùng của request hiện tại.
/// IPAddress lấy từ HttpContext ở server, không tin dữ liệu client gửi (spec 13.2).
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    int? UserId { get; }

    string? UserName { get; }

    int? DepartmentId { get; }

    IReadOnlyCollection<string> Roles { get; }

    /// <summary>Header X-Device-Id do tablet gửi (spec 13.1 DeviceId).</summary>
    string? DeviceId { get; }

    /// <summary>IP lấy server-side.</summary>
    string? IpAddress { get; }

    /// <summary>Gom các audit log phát sinh trong cùng một HTTP request.</summary>
    Guid CorrelationId { get; }

    /// <summary>Claim jti của Access Token hiện tại (dùng cho JWT revocation khi logout).</summary>
    string? TokenId { get; }

    /// <summary>Thời điểm hết hạn (UTC) của Access Token hiện tại.</summary>
    DateTime? TokenExpiresAtUtc { get; }

    bool IsInRole(string roleCode);
}
