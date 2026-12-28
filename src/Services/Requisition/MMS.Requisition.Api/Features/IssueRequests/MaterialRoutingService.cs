namespace MMS.Requisition.Features.IssueRequests;

/// <summary>
/// Kết quả phân luồng xử lý cho một vật tư dựa trên Material Master (v2 Mục 3.5).
/// </summary>
public sealed record MaterialRoutingDecision(
    int MaterialId,
    string MaterialCode,
    string RoutingType,
    string RoutingLabel,
    int? DestinationWarehouseId,
    string? DestinationWarehouseCode,
    bool RequiresBudget,
    bool RequiresGpsPicking,
    bool RequiresPacking,
    bool RequiresFifo,
    string PolicyNote);

/// <summary>
/// Routing Rule Service dựa hoàn toàn trên Material Master (không hardcode ở Controller).
/// </summary>
public sealed class MaterialRoutingService
{
    public MaterialRoutingDecision Resolve(Material material)
    {
        var routingType = string.IsNullOrWhiteSpace(material.MaterialRoutingType)
            ? MaterialRoutingTypes.Normal
            : material.MaterialRoutingType;

        return routingType switch
        {
            MaterialRoutingTypes.Paint => new MaterialRoutingDecision(
                material.Id,
                material.MaterialCode,
                MaterialRoutingTypes.Paint,
                MaterialRoutingTypes.Label(MaterialRoutingTypes.Paint),
                material.DestinationWarehouseId ?? material.DefaultWarehouseId,
                material.DestinationWarehouseCode ?? material.DefaultWarehouseCode,
                RequiresBudget: material.BudgetRequired,
                RequiresGpsPicking: false,
                RequiresPacking: material.PackingRequired,
                RequiresFifo: material.FIFORequired,
                PolicyNote: "Paint material: routed directly to the Paint Warehouse, separate from the standard GPS picking workflow."),

            MaterialRoutingTypes.Special => new MaterialRoutingDecision(
                material.Id,
                material.MaterialCode,
                MaterialRoutingTypes.Special,
                MaterialRoutingTypes.Label(MaterialRoutingTypes.Special),
                material.DestinationWarehouseId ?? material.DefaultWarehouseId,
                material.DestinationWarehouseCode ?? material.DefaultWarehouseCode,
                RequiresBudget: material.BudgetRequired,
                RequiresGpsPicking: true,
                RequiresPacking: material.PackingRequired,
                RequiresFifo: material.FIFORequired,
                PolicyNote: "Special material: uses custom destination warehouse and packing controls per Material Master."),

            _ => new MaterialRoutingDecision(
                material.Id,
                material.MaterialCode,
                MaterialRoutingTypes.Normal,
                MaterialRoutingTypes.Label(MaterialRoutingTypes.Normal),
                material.DestinationWarehouseId ?? material.DefaultWarehouseId,
                material.DestinationWarehouseCode ?? material.DefaultWarehouseCode,
                RequiresBudget: material.BudgetRequired,
                RequiresGpsPicking: true,
                RequiresPacking: material.PackingRequired,
                RequiresFifo: material.FIFORequired,
                PolicyNote: material.BudgetRequired
                    ? "Standard material: Leader Approval (Reserve Budget) -> GPS -> FIFO Picking -> Issue."
                    : "Budget-exempt standard material (BudgetRequired = false): skips budget check and reservation."),
        };
    }

    /// <summary>
    /// Kiểm tra nhất quán phân luồng khi tạo Issue Request:
    /// không cho trộn lẫn vật tư Paint (kho Sơn) chung phiếu với vật tư Normal đi kho khác.
    /// </summary>
    public void ValidateIssueRequestRouting(IReadOnlyList<Material> materials, int requestedWarehouseId)
    {
        if (materials.Count == 0)
        {
            return;
        }

        var decisions = materials.Select(Resolve).ToList();
        var hasPaint  = decisions.Any(d => d.RoutingType == MaterialRoutingTypes.Paint);
        var hasNormal = decisions.Any(d => d.RoutingType == MaterialRoutingTypes.Normal);

        if (hasPaint && hasNormal)
        {
            throw new BusinessRuleException(
                RequisitionErrors.MaterialRoutingMismatch,
                "Cannot mix Paint materials (Paint Warehouse) with standard materials (GPS) in the same request. Please split into separate requests.");
        }

        foreach (var d in decisions.Where(x => x.RoutingType == MaterialRoutingTypes.Paint && x.DestinationWarehouseId.HasValue))
        {
            if (d.DestinationWarehouseId!.Value != requestedWarehouseId)
            {
                throw new BusinessRuleException(
                        RequisitionErrors.MaterialRoutingMismatch,
                        $"Paint material {d.MaterialCode} must use the Paint Warehouse ({d.DestinationWarehouseCode ?? $"#{d.DestinationWarehouseId}"}).")
                    .With("materialCode", d.MaterialCode)
                    .With("expectedWarehouseId", d.DestinationWarehouseId.Value);
            }
        }
    }
}
