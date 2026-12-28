namespace MMS.Reporting.Features.Audit;

/// <summary>Một dòng audit log (spec 13.1).</summary>
public sealed record AuditLogDto(
    long Id,
    int? UserId,
    string? UserName,
    string Action,
    string EntityType,
    string? EntityId,
    string? OldValue,
    string? NewValue,
    string? DeviceId,
    string? IPAddress,
    string? Description,
    Guid? CorrelationId,
    DateTime CreatedAt);

/// <summary>Bộ lọc màn hình Audit Log.</summary>
public sealed class AuditLogFilter
{
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Action { get; set; }
    public int? UserId { get; set; }
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }
}
