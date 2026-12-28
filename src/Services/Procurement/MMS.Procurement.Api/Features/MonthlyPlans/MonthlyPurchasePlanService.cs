namespace MMS.Procurement.Features.MonthlyPlans;

/// <summary>
/// Nghiệp vụ Kế hoạch đặt hàng theo tháng (PO Month - Monthly Purchase Plans):
/// Tự động gợi ý số lượng theo tồn kho + tiêu thụ 3 tháng, phê duyệt kế hoạch,
/// và 1-click gom dòng theo Nhà cung cấp để sinh PO hàng loạt.
/// </summary>
public sealed class MonthlyPurchasePlanService
{
    private readonly IMonthlyPlanRepository _repo;
    private readonly IWarehouseRepository       _warehouses;
    private readonly IMaterialRepository        _materials;
    private readonly ISupplierRepository   _catalog;
    private readonly PurchaseOrderService       _purchaseOrders;
    private readonly InboundRequestService      _inboundRequests;
    private readonly IUnitOfWork                _uow;
    private readonly ICurrentUser               _currentUser;
    private readonly IDateTimeProvider          _clock;

    public MonthlyPurchasePlanService(
        IMonthlyPlanRepository repo,
        IWarehouseRepository warehouses,
        IMaterialRepository materials,
        ISupplierRepository catalog,
        PurchaseOrderService purchaseOrders,
        InboundRequestService inboundRequests,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IDateTimeProvider clock)
    {
        _repo            = repo;
        _warehouses      = warehouses;
        _materials       = materials;
        _catalog         = catalog;
        _purchaseOrders  = purchaseOrders;
        _inboundRequests = inboundRequests;
        _uow             = uow;
        _currentUser     = currentUser;
        _clock           = clock;
    }

    public Task<IReadOnlyList<MonthlyPlanListItemDto>> SearchAsync(
        int? year, int? month, int? warehouseId, string? status, CancellationToken ct = default) =>
        _repo.SearchMonthlyPlansAsync(year, month, warehouseId, status, ct);

    public async Task<MonthlyPlanDetailDto> GetAsync(int id, CancellationToken ct = default) =>
        await _repo.GetMonthlyPlanByIdAsync(id, ct)
        ?? throw new NotFoundException("Monthly purchase plan not found.");

    public Task<MonthlyPlanDetailDto> CreateAsync(
        CreateMonthlyPlanInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            if (input.PlanMonth is < 1 or > 12)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Plan month must be between 1 and 12.");
            }

            if (input.Items.Count == 0)
            {
                throw new BusinessRuleException(ProcurementErrors.RequestEmpty, "Monthly purchase plan must include at least one material line.");
            }

            _ = await _warehouses.GetByIdAsync(input.WarehouseId, innerCt)
                ?? throw new NotFoundException("Warehouse not found.");

            // Tránh tạo trùng kế hoạch cho cùng Tháng/Năm/Kho.
            var existing = await _repo.SearchMonthlyPlansAsync(input.PlanYear, input.PlanMonth, input.WarehouseId, null, innerCt);
            if (existing.Count > 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.DuplicateCode,
                    $"A monthly purchase plan for {input.PlanMonth:D2}/{input.PlanYear} already exists for this warehouse ({existing[0].PlanCode}).");
            }

            var prepared = await PrepareItemsAsync(input.Items, innerCt);
            var code     = await _repo.NextPlanCodeAsync(input.PlanYear, input.PlanMonth, innerCt);
            var total    = prepared.Sum(x => x.PlannedAmount);

            var planId = await _repo.InsertMonthlyPlanAsync(
                code, input.PlanYear, input.PlanMonth, input.WarehouseId,
                total, input.Notes?.Trim(), _currentUser.UserId!.Value, innerCt);

            foreach (var item in prepared)
            {
                await _repo.InsertMonthlyPlanItemAsync(
                    planId, item.SupplierId, item.MaterialId,
                    item.CurrentStock, item.MinStockLevel, item.AvgMonthlyUsage,
                    item.SuggestedQty, item.PlannedQty, item.UnitPrice, item.PlannedAmount,
                    item.Note, innerCt);
            }

            return (await _repo.GetMonthlyPlanByIdAsync(planId, innerCt))!;
        }, cancellationToken: ct);

    public Task<MonthlyPlanDetailDto> UpdateAsync(
        int id, UpdateMonthlyPlanInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var plan = await _repo.GetMonthlyPlanByIdAsync(id, innerCt)
                       ?? throw new NotFoundException("Monthly purchase plan not found.");

            if (plan.Status != "Draft")
            {
                throw new BusinessRuleException(
                    ProcurementErrors.RequestNotEditable, "Only draft monthly plans can be edited.");
            }

            if (input.Items.Count == 0)
            {
                throw new BusinessRuleException(ProcurementErrors.RequestEmpty, "Monthly purchase plan must include at least one material line.");
            }

            var prepared = await PrepareItemsAsync(input.Items, innerCt);
            var total    = prepared.Sum(x => x.PlannedAmount);

            var affected = await _repo.UpdateMonthlyPlanAsync(id, total, input.Notes?.Trim(), innerCt);
            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.InvalidStatusTransition, "This plan is no longer in Draft status.");
            }

            await _repo.DeleteMonthlyPlanItemsAsync(id, innerCt);

            foreach (var item in prepared)
            {
                await _repo.InsertMonthlyPlanItemAsync(
                    id, item.SupplierId, item.MaterialId,
                    item.CurrentStock, item.MinStockLevel, item.AvgMonthlyUsage,
                    item.SuggestedQty, item.PlannedQty, item.UnitPrice, item.PlannedAmount,
                    item.Note, innerCt);
            }

            return (await _repo.GetMonthlyPlanByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    public Task<MonthlyPlanDetailDto> SubmitAsync(int id, CancellationToken ct = default) =>
        TransitionAsync(id, "Draft", "Submitted", ct);

    public Task<MonthlyPlanDetailDto> ApproveAsync(int id, CancellationToken ct = default) =>
        TransitionAsync(id, "Submitted", "Approved", ct);

    public Task<MonthlyPlanDetailDto> CloseAsync(int id, CancellationToken ct = default) =>
        TransitionAsync(id, "Approved", "Closed", ct);

    /// <summary>
    /// 1-click gom các dòng còn thiếu của kế hoạch đã duyệt theo Nhà cung cấp
    /// để sinh các Đơn mua hàng (PO) và tự động gắn liên kết theo dõi tiến độ.
    /// </summary>
    public Task<IReadOnlyList<PurchaseOrderDto>> CreatePurchaseOrdersAsync(
        int id, CreatePosFromMonthlyPlanInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync<IReadOnlyList<PurchaseOrderDto>>(async innerCt =>
        {
            var plan = await _repo.GetMonthlyPlanByIdAsync(id, innerCt)
                       ?? throw new NotFoundException("Monthly purchase plan not found.");

            if (plan.Status != "Approved")
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    "Only approved monthly plans can generate Purchase Orders (POs).");
            }

            var selectedIds = input.PlanItemIds is { Count: > 0 }
                ? input.PlanItemIds.ToHashSet()
                : null;

            var eligible = plan.Items
                .Where(i => i.RemainingToOrder > 0 && (selectedIds is null || selectedIds.Contains(i.Id)))
                .ToList();

            if (eligible.Count == 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed,
                    "No plan items have remaining quantity to order.");
            }

            var today   = DateOnly.FromDateTime(_clock.UtcNow);
            var created = new List<PurchaseOrderDto>();

            foreach (var group in eligible.GroupBy(i => i.SupplierId))
            {
                int? supplierId = group.Key;
                string supplierName = "Unspecified Supplier";
                string? supplierCode = null;
                string? supplierEmail = null;

                if (supplierId is int sid)
                {
                    var supplier = await _catalog.GetSupplierByIdAsync(sid, innerCt)
                                   ?? throw new NotFoundException("Supplier not found.");
                    supplierName  = supplier.Name;
                    supplierCode  = supplier.Code;
                    supplierEmail = supplier.Email;
                }

                var poLines = group
                    .Select(i => new PurchaseOrderLineInput(i.MaterialId, i.RemainingToOrder, i.UnitPrice, i.Note))
                    .ToList();

                var po = await _purchaseOrders.CreateAsync(
                    new SavePurchaseOrderRequest(
                        supplierName,
                        supplierCode,
                        plan.WarehouseId,
                        BinId: null,
                        OrderDate: today,
                        ExpectedDate: input.ExpectedDate,
                        Notes: $"Generated from monthly purchase plan {plan.PlanMonth:D2}/{plan.PlanYear} ({plan.PlanCode})",
                        Lines: poLines,
                        SupplierId: supplierId,
                        SupplierEmail: supplierEmail),
                    innerCt);

                if (input.AutoSubmit)
                {
                    po = await _purchaseOrders.SubmitAsync(po.Id, innerCt);
                }

                // Gắn liên kết ngược từng dòng kế hoạch -> dòng PO để theo dõi Ordered & Received!
                var poLineByMaterial = po.Lines.ToDictionary(l => l.MaterialId);
                foreach (var planItem in group)
                {
                    if (poLineByMaterial.TryGetValue(planItem.MaterialId, out var poLine))
                    {
                        // Trần "đã đặt + phần mới <= kế hoạch" nằm trong câu
                        // UPDATE, nên hai request chạy song song chỉ một cái
                        // cộng được. 0 dòng nghĩa là mình thua (E34).
                        var linked = await _repo.AddOrderLinkAsync(
                            planItem.Id, poLine.Id, planItem.RemainingToOrder, innerCt);

                        if (linked == 0)
                        {
                            throw new ConflictException(
                                    ErrorCodes.ConcurrencyConflict,
                                    $"{planItem.MaterialCode}: this plan line was just ordered by someone else. "
                                    + "Please reload the plan and try again.")
                                .With("materialCode", planItem.MaterialCode);
                        }
                    }
                }

                created.Add(po);
            }

            return created;
        }, cancellationToken: ct);

    /// <summary>
    /// Gom các dòng kế hoạch tháng đã duyệt theo Nhà cung cấp để tạo các
    /// Đơn nhập kho (Inbound Requests) ở trạng thái Draft (luồng 1 cửa mới).
    /// </summary>
    public Task<IReadOnlyList<InboundRequestDetailDto>> CreateInboundRequestsAsync(
        int id, CreatePosFromMonthlyPlanInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync<IReadOnlyList<InboundRequestDetailDto>>(async innerCt =>
        {
            var plan = await _repo.GetMonthlyPlanByIdAsync(id, innerCt)
                       ?? throw new NotFoundException("Monthly purchase plan not found.");

            if (plan.Status != "Approved")
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    "Only approved monthly plans can generate Inbound Orders.");
            }

            var selectedIds = input.PlanItemIds is { Count: > 0 }
                ? input.PlanItemIds.ToHashSet()
                : null;

            var eligible = plan.Items
                .Where(i => i.RemainingToOrder > 0 && (selectedIds is null || selectedIds.Contains(i.Id)))
                .ToList();

            if (eligible.Count == 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed,
                    "No plan items have remaining quantity to order.");
            }

            var created = new List<InboundRequestDetailDto>();

            foreach (var group in eligible.GroupBy(i => i.SupplierId))
            {
                var lines = group
                    .Select(i => new InboundRequestLineInput(
                        i.MaterialId,
                        i.RemainingToOrder,
                        i.UnitPrice,
                        i.Note))
                    .ToList();

                var req = await _inboundRequests.CreateAsync(
                    new SaveInboundRequestInput(
                        InboundType: "PurchaseOrder",
                        WarehouseId: plan.WarehouseId,
                        BinId: null,
                        SupplierId: group.Key,
                        ReferencePoNumber: null,
                        ExpectedDate: input.ExpectedDate,
                        Purpose: $"Dự trù tháng {plan.PlanMonth:D2}/{plan.PlanYear} ({plan.PlanCode})",
                        Notes: $"Generated from monthly plan {plan.PlanMonth:D2}/{plan.PlanYear} ({plan.PlanCode})",
                        Lines: lines,
                        PurchaseOrderId: null),
                    innerCt);

                if (input.AutoSubmit)
                {
                    req = await _inboundRequests.SubmitAsync(req.Id, innerCt);
                }

                // Giữ chỗ trên kế hoạch, nếu không bấm lần nữa lại sinh trùng phiếu.
                var lineByMaterial = req.Lines.ToDictionary(l => l.MaterialId);
                foreach (var planItem in group)
                {
                    if (await _repo.AddInboundLinkAsync(
                            planItem.Id, lineByMaterial[planItem.MaterialId].Id, planItem.RemainingToOrder, innerCt) == 0)
                    {
                        throw new ConflictException(
                                ErrorCodes.ConcurrencyConflict,
                                $"{planItem.MaterialCode}: this plan line was just ordered by someone else. "
                                + "Please reload the plan and try again.")
                            .With("materialCode", planItem.MaterialCode);
                    }
                }

                created.Add(req);
            }

            return created;
        }, cancellationToken: ct);

    private Task<MonthlyPlanDetailDto> TransitionAsync(
        int id, string from, string to, CancellationToken ct) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var plan = await _repo.GetMonthlyPlanByIdAsync(id, innerCt)
                       ?? throw new NotFoundException("Monthly purchase plan not found.");

            if (plan.Status != from)
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    $"Plan is currently in '{plan.StatusLabel}' status and cannot transition to '{to}'.");
            }

            var affected = await _repo.ChangeMonthlyPlanStatusAsync(
                id, from, to, _currentUser.UserId, _clock.UtcNow, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.InvalidStatusTransition, "Plan status was concurrently modified.");
            }

            return (await _repo.GetMonthlyPlanByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    private async Task<List<(int MaterialId, int? SupplierId, decimal CurrentStock, decimal MinStockLevel,
        decimal AvgMonthlyUsage, decimal SuggestedQty, decimal PlannedQty, decimal UnitPrice, decimal PlannedAmount, string? Note)>>
        PrepareItemsAsync(IReadOnlyList<MonthlyPlanItemInput> inputs, CancellationToken ct)
    {
        var dup = inputs.GroupBy(i => i.MaterialId).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null)
        {
            throw new BusinessRuleException(
                ProcurementErrors.PoDuplicateMaterial, "Each material can appear only once in a monthly purchase plan.");
        }

        var list = new List<(int, int?, decimal, decimal, decimal, decimal, decimal, decimal, decimal, string?)>();

        foreach (var item in inputs)
        {
            if (item.PlannedQuantity < 0)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Planned quantity cannot be negative.");
            }

            var mat = await _materials.GetByIdAsync(item.MaterialId, ct)
                      ?? throw new NotFoundException("Material not found.");

            // Chặn ngay lúc lưu: kế hoạch duyệt rồi thì không sửa được nữa, mà
            // sinh phiếu nhập lại đòi vật tư đúng nhà cung cấp.
            if (item.SupplierId is int supplierId && mat.SupplierId != supplierId)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed,
                    $"Material '{mat.MaterialCode}' does not belong to the selected supplier.");
            }

            var price = item.UnitPrice >= 0 ? item.UnitPrice : mat.StandardPrice;
            list.Add((
                mat.Id,
                item.SupplierId,
                item.CurrentStockSnapshot,
                item.MinStockLevel,
                item.AvgMonthlyUsage,
                item.SuggestedQuantity,
                item.PlannedQuantity,
                price,
                Math.Round(item.PlannedQuantity * price, 2),
                item.Note?.Trim()));
        }

        return list;
    }
}
