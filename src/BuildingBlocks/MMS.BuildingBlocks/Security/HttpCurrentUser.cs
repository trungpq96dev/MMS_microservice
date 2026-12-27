using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace MMS.BuildingBlocks;

/// <summary>
/// Người dùng của request hiện tại, đọc từ HttpContext.
///
/// IPAddress lấy ở server; DeviceId nhận từ header X-Device-Id nhưng chỉ dùng để
/// ghi nhận, không bao giờ dùng để phân quyền (spec 13.2, 19.4).
/// </summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    /// <summary>Header tablet gửi kèm để nhận diện thiết bị.</summary>
    public const string DeviceIdHeader = "X-Device-Id";

    /// <summary>Header gom log của cùng một request.</summary>
    public const string CorrelationIdHeader = "X-Correlation-Id";

    private readonly MessageActor _actor;
    private readonly IHttpContextAccessor _accessor;
    private readonly Lazy<Guid> _correlationId;

    public HttpCurrentUser(IHttpContextAccessor accessor, MessageActor actor)
    {
        _actor         = actor;
        _accessor      = accessor;
        _correlationId = new Lazy<Guid>(ResolveCorrelationId);
    }

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public int? UserId =>
        int.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : _actor.UserId;

    public string? UserName => Principal?.FindFirstValue(ClaimTypes.Name) ?? _actor.UserName;

    public int? DepartmentId =>
        int.TryParse(Principal?.FindFirstValue(MmsClaimTypes.DepartmentId), out var id) ? id : null;

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray() ?? [];

    public string? DeviceId =>
        _accessor.HttpContext?.Request.Headers[DeviceIdHeader].FirstOrDefault();

    public string? IpAddress =>
        _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public Guid CorrelationId => _correlationId.Value;

    public string? TokenId => Principal?.FindFirstValue(JwtRegisteredClaimNames.Jti);

    public DateTime? TokenExpiresAtUtc
    {
        get
        {
            var raw = Principal?.FindFirstValue(JwtRegisteredClaimNames.Exp);
            return long.TryParse(raw, out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
                : null;
        }
    }

    public bool IsInRole(string roleCode) =>
        Principal?.IsInRole(roleCode) ?? false;

    private Guid ResolveCorrelationId()
    {
        var header = _accessor.HttpContext?.Request.Headers[CorrelationIdHeader].FirstOrDefault();

        return Guid.TryParse(header, out var parsed) ? parsed : Guid.NewGuid();
    }
}
