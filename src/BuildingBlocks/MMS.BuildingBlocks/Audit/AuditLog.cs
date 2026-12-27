namespace MMS.BuildingBlocks;

/// <summary>Bản ghi audit (bảng dbo.AuditLogs, spec 13.1).</summary>
public sealed class AuditLog
{
    public long     Id { get; set; }
    public int?     UserId { get; set; }
    public string?  UserName { get; set; }
    public string   Action { get; set; } = string.Empty;
    public string   EntityType { get; set; } = string.Empty;
    public string?  EntityId { get; set; }
    public string?  OldValue { get; set; }
    public string?  NewValue { get; set; }
    public string?  DeviceId { get; set; }
    public string?  IPAddress { get; set; }
    public string?  Description { get; set; }
    public Guid?    CorrelationId { get; set; }
    public DateTime CreatedAt { get; set; }
}
