namespace MMS.Procurement.Features.MonthlyPlans;

public sealed class MonthlyPlanRepository(
    IUnitOfWork uow)
    : IMonthlyPlanRepository
{
    private readonly IUnitOfWork _uow = uow;

    // --------------------------------------------------- PO Month (Monthly Plan)

    public async Task<string> NextPlanCodeAsync(int year, int month, CancellationToken ct = default)
    {
        const string prefix = "POM";
        var periodKey = $"{year:D4}{month:D2}";
        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D3}";
    }

    public async Task<IReadOnlyList<MonthlyPlanListItemDto>> SearchMonthlyPlansAsync(
        int? year, int? month, int? warehouseId, string? status, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<PlanListRow>(
            "dbo.usp_PoMonth_Search",
            new { PlanYear = year, PlanMonth = month, WarehouseId = warehouseId, Status = status }, ct);

        return rows.Select(r => new MonthlyPlanListItemDto(
            r.Id, r.PlanCode, r.PlanYear, r.PlanMonth, r.WarehouseId, r.WarehouseCode, r.WarehouseName,
            r.Status, PlanStatusLabel(r.Status), r.TotalPlannedAmount, r.Notes,
            r.CreatedByFullName, r.ApprovedByFullName, r.ApprovedAt, r.CreatedAt,
            r.ItemCount, r.TotalPlannedQuantity, r.TotalOrderedQuantity, r.TotalReceivedQuantity,
            r.TotalPlannedQuantity > 0 ? Math.Round(r.TotalOrderedQuantity / r.TotalPlannedQuantity * 100m, 1) : 0m,
            r.TotalPlannedQuantity > 0 ? Math.Round(r.TotalReceivedQuantity / r.TotalPlannedQuantity * 100m, 1) : 0m)).ToList();
    }

    public async Task<MonthlyPlanDetailDto?> GetMonthlyPlanByIdAsync(int id, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_PoMonth_GetById", new { Id = id }, ct);

        var h = await grid.ReadFirstOrDefaultAsync<PlanHeaderRow>();
        if (h is null)
        {
            return null;
        }

        var items = (await grid.ReadAsync<PlanItemRow>()).Select(i => new MonthlyPlanItemDto(
            i.Id, i.PlanId, i.SupplierId, i.SupplierCode, i.SupplierName, i.SupplierEmail,
            i.MaterialId, i.MaterialCode, i.MaterialName, i.UomCode,
            i.CurrentStockSnapshot, i.MinStockLevel, i.AvgMonthlyUsage,
            i.SuggestedQuantity, i.PlannedQuantity, i.UnitPrice, i.PlannedAmount,
            i.OrderedQuantity, i.ReceivedQuantity,
            Math.Max(0, i.PlannedQuantity - i.OrderedQuantity), i.Note)).ToList();

        var linked = (await grid.ReadAsync<LinkedPoRow>()).Select(p => new MonthlyPlanLinkedPoDto(
            p.Id, p.PONumber, p.SupplierName, p.Status, PurchaseOrderStatuses.Label(p.Status),
            p.TotalAmount, p.OrderDate)).ToList();

        var inbounds = (await grid.ReadAsync<LinkedInboundRow>()).Select(r => new MonthlyPlanLinkedInboundDto(
            r.Id, r.RequestNumber, r.SupplierName, r.Status, PurchaseOrderStatuses.Label(r.Status),
            r.TotalAmount, r.RequestDate)).ToList();

        return new MonthlyPlanDetailDto(
            h.Id, h.PlanCode, h.PlanYear, h.PlanMonth, h.WarehouseId, h.WarehouseCode, h.WarehouseName,
            h.Status, PlanStatusLabel(h.Status), h.TotalPlannedAmount, h.Notes,
            h.CreatedByFullName, h.ApprovedByFullName, h.ApprovedAt, h.CreatedAt,
            items, linked, inbounds);
    }

    public Task<int> InsertMonthlyPlanAsync(
        string planCode, int year, int month, int warehouseId,
        decimal totalPlannedAmount, string? notes, int createdByUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_Insert",
            new
            {
                PlanCode           = planCode,
                PlanYear           = year,
                PlanMonth          = month,
                WarehouseId        = warehouseId,
                TotalPlannedAmount = totalPlannedAmount,
                Notes              = notes,
                CreatedByUserId    = createdByUserId,
            }, ct);

    public Task<int> UpdateMonthlyPlanAsync(
        int id, decimal totalPlannedAmount, string? notes, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_Update",
            new { Id = id, TotalPlannedAmount = totalPlannedAmount, Notes = notes }, ct);

    public Task DeleteMonthlyPlanItemsAsync(int planId, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync("dbo.usp_PoMonth_DeleteItems", new { PlanId = planId }, ct);

    public Task<int> InsertMonthlyPlanItemAsync(
        int planId, int? supplierId, int materialId,
        decimal currentStock, decimal minStockLevel, decimal avgMonthlyUsage,
        decimal suggestedQuantity, decimal plannedQuantity, decimal unitPrice,
        decimal plannedAmount, string? note, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_InsertItem",
            new
            {
                PlanId               = planId,
                SupplierId           = supplierId,
                MaterialId           = materialId,
                CurrentStockSnapshot = currentStock,
                MinStockLevel        = minStockLevel,
                AvgMonthlyUsage      = avgMonthlyUsage,
                SuggestedQuantity    = suggestedQuantity,
                PlannedQuantity      = plannedQuantity,
                UnitPrice            = unitPrice,
                PlannedAmount        = plannedAmount,
                Note                 = note,
            }, ct);

    public Task<int> ChangeMonthlyPlanStatusAsync(
        int id, string fromStatus, string toStatus, int? actorUserId, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_ChangeStatus",
            new { Id = id, FromStatus = fromStatus, ToStatus = toStatus, ActorUserId = actorUserId, Now = now }, ct);

    public Task<int> AddOrderLinkAsync(int planItemId, int purchaseOrderDetailId, decimal quantity, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_AddOrderLink",
            new { PlanItemId = planItemId, PurchaseOrderDetailId = purchaseOrderDetailId, Quantity = quantity }, ct);

    public async Task<IReadOnlyList<PlanOrderLink>> GetOrderLinksForOrderAsync(
        int purchaseOrderId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<PlanOrderLink>(
            "dbo.usp_PoMonth_GetOrderLinksForOrder",
            new { PurchaseOrderId = purchaseOrderId }, ct)];

    public Task<int> ReleaseOrderLinksForOrderAsync(int purchaseOrderId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_ReleaseOrderLinksForOrder",
            new { PurchaseOrderId = purchaseOrderId }, ct);

    public Task<int> AddInboundLinkAsync(int planItemId, int inboundRequestDetailId, decimal quantity, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_AddInboundLink",
            new { PlanItemId = planItemId, InboundRequestDetailId = inboundRequestDetailId, Quantity = quantity }, ct);

    public async Task<IReadOnlyList<PlanOrderLink>> GetInboundLinksAsync(int inboundRequestId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<PlanOrderLink>(
            "dbo.usp_PoMonth_GetInboundLinks", new { InboundRequestId = inboundRequestId }, ct)];

    public Task<int> RemoveInboundLinksAsync(int inboundRequestId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_RemoveInboundLinks", new { InboundRequestId = inboundRequestId }, ct);

    public Task<int> SyncInboundLinksAsync(int inboundRequestId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PoMonth_SyncInboundLinks", new { InboundRequestId = inboundRequestId }, ct);

    private static string PlanStatusLabel(string status) => status switch
    {
        "Draft"     => "Draft",
        "Submitted" => "Pending Approval",
        "Approved"  => "Approved",
        "Closed"    => "Closed",
        _           => status,
    };

    private sealed class PlanListRow
    {
        public int      Id { get; set; }
        public string   PlanCode { get; set; } = string.Empty;
        public int      PlanYear { get; set; }
        public int      PlanMonth { get; set; }
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public string   Status { get; set; } = string.Empty;
        public decimal  TotalPlannedAmount { get; set; }
        public string?  Notes { get; set; }
        public string   CreatedByFullName { get; set; } = string.Empty;
        public string?  ApprovedByFullName { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public int      ItemCount { get; set; }
        public decimal  TotalPlannedQuantity { get; set; }
        public decimal  TotalOrderedQuantity { get; set; }
        public decimal  TotalReceivedQuantity { get; set; }
    }

    private sealed class PlanHeaderRow
    {
        public int      Id { get; set; }
        public string   PlanCode { get; set; } = string.Empty;
        public int      PlanYear { get; set; }
        public int      PlanMonth { get; set; }
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public string   Status { get; set; } = string.Empty;
        public decimal  TotalPlannedAmount { get; set; }
        public string?  Notes { get; set; }
        public string   CreatedByFullName { get; set; } = string.Empty;
        public string?  ApprovedByFullName { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    private sealed class PlanItemRow
    {
        public int     Id { get; set; }
        public int     PlanId { get; set; }
        public int?    SupplierId { get; set; }
        public string? SupplierCode { get; set; }
        public string? SupplierName { get; set; }
        public string? SupplierEmail { get; set; }
        public int     MaterialId { get; set; }
        public string  MaterialCode { get; set; } = string.Empty;
        public string  MaterialName { get; set; } = string.Empty;
        public string  UomCode { get; set; } = string.Empty;
        public decimal CurrentStockSnapshot { get; set; }
        public decimal MinStockLevel { get; set; }
        public decimal AvgMonthlyUsage { get; set; }
        public decimal SuggestedQuantity { get; set; }
        public decimal PlannedQuantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal PlannedAmount { get; set; }
        public decimal OrderedQuantity { get; set; }
        public decimal ReceivedQuantity { get; set; }
        public string? Note { get; set; }
    }

    private sealed class LinkedInboundRow
    {
        public int      Id { get; set; }
        public string   RequestNumber { get; set; } = string.Empty;
        public string   SupplierName { get; set; } = string.Empty;
        public string   Status { get; set; } = string.Empty;
        public decimal  TotalAmount { get; set; }
        public DateTime RequestDate { get; set; }
    }

    private sealed class LinkedPoRow
    {
        public int      Id { get; set; }
        public string   PONumber { get; set; } = string.Empty;
        public string   SupplierName { get; set; } = string.Empty;
        public string   Status { get; set; } = string.Empty;
        public decimal  TotalAmount { get; set; }
        public DateOnly OrderDate { get; set; }
    }
}
