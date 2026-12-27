namespace MMS.Contracts;

/// <summary>Warehouse (đối chiếu SAP) yêu cầu cộng thêm ngân sách cho phòng ban.</summary>
public sealed record BudgetTopUpApproved(
    int AdjustmentId, string AdjustmentNumber, int DepartmentId, int BudgetPeriodId, decimal Amount, string Reason, EventActor Actor)
    : IIntegrationEvent
{
    public static string RoutingKey => "warehouse.budget-top-up.approved";
}

/// <summary>Requisition trả lời: đã ghi sổ ngân sách, hoặc vì sao không ghi được.</summary>
public sealed record BudgetTopUpPosted(int AdjustmentId, long? BudgetTransactionId, string? Error) : IIntegrationEvent
{
    public static string RoutingKey => "requisition.budget-top-up.posted";
}

/// <summary>Mỗi dòng audit của mọi service, gom về Reporting. Service + SourceId là duy nhất.</summary>
public sealed record AuditRecorded(
    string Service, long SourceId, int? UserId, string? UserName, string Action, string EntityType, string? EntityId,
    string? OldValue, string? NewValue, string? DeviceId, string? IPAddress, string? Description,
    Guid? CorrelationId, DateTime CreatedAt) : IIntegrationEvent
{
    public static string RoutingKey => "audit.recorded";
}
