namespace MMS.Procurement.Features.PurchaseRequests;

/// <summary>
/// Nghiệp vụ Yêu cầu đặt hàng (Purchase Requests - PR):
/// Draft -> Submitted -> Approved -> ConvertedToPO (hoặc Rejected / Cancelled).
/// </summary>
public sealed class PurchaseRequestService
{
    private readonly IPurchaseRequestRepository _repo;
    private readonly IMaterialRepository        _materials;
    private readonly IWarehouseRepository       _warehouses;
    private readonly ISupplierRepository   _catalog;
    private readonly PurchaseOrderService       _purchaseOrders;
    private readonly IUnitOfWork                _uow;
    private readonly ICurrentUser               _currentUser;
    private readonly IDateTimeProvider          _clock;

    public PurchaseRequestService(
        IPurchaseRequestRepository repo,
        IMaterialRepository materials,
        IWarehouseRepository warehouses,
        ISupplierRepository catalog,
        PurchaseOrderService purchaseOrders,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IDateTimeProvider clock)
    {
        _repo           = repo;
        _materials      = materials;
        _warehouses     = warehouses;
        _catalog        = catalog;
        _purchaseOrders = purchaseOrders;
        _uow            = uow;
        _currentUser    = currentUser;
        _clock          = clock;
    }

    public Task<PagedResult<PurchaseRequestListItemDto>> SearchAsync(
        PagedQuery query, PurchaseRequestFilter filter, CancellationToken ct = default) =>
        _repo.SearchPurchaseRequestsAsync(query, filter, ct);

    public async Task<PurchaseRequestDetailDto> GetAsync(int id, CancellationToken ct = default) =>
        await _repo.GetPurchaseRequestByIdAsync(id, ct)
        ?? throw new NotFoundException("Purchase request not found.");

    public Task<PurchaseRequestDetailDto> CreateAsync(
        SavePurchaseRequestInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            ValidateInput(input);
            _ = await _warehouses.GetByIdAsync(input.WarehouseId, innerCt)
                ?? throw new NotFoundException("Warehouse not found.");

            var prepared = await PrepareLinesAsync(input.Lines, innerCt);
            var number   = await _repo.NextPrNumberAsync(_clock.UtcNow, innerCt);
            var total    = prepared.Sum(l => l.LineAmount);

            var id = await _repo.InsertPurchaseRequestAsync(
                number, _currentUser.UserId!.Value, input.WarehouseId, input.RequiredDate,
                input.Purpose.Trim(), "Draft", total, input.Notes?.Trim(), innerCt);

            var lineNo = 0;
            foreach (var line in prepared)
            {
                lineNo++;
                await _repo.InsertPurchaseRequestDetailAsync(
                    id, lineNo, line.MaterialId, line.SupplierId,
                    line.Qty, line.Price, line.LineAmount, line.Note, innerCt);
            }

            return (await _repo.GetPurchaseRequestByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    public Task<PurchaseRequestDetailDto> UpdateAsync(
        int id, SavePurchaseRequestInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            ValidateInput(input);
            var existing = await _repo.GetPurchaseRequestByIdAsync(id, innerCt)
                           ?? throw new NotFoundException("Purchase request not found.");

            if (existing.Status != "Draft")
            {
                throw new BusinessRuleException(
                    ProcurementErrors.RequestNotEditable, "Only draft purchase requests can be edited.");
            }

            var prepared = await PrepareLinesAsync(input.Lines, innerCt);
            var total    = prepared.Sum(l => l.LineAmount);

            var affected = await _repo.UpdatePurchaseRequestAsync(
                id, input.WarehouseId, input.RequiredDate, input.Purpose.Trim(),
                total, input.Notes?.Trim(), innerCt);

            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.InvalidStatusTransition, "This purchase request is no longer in Draft status.");
            }

            await _repo.DeletePurchaseRequestDetailsAsync(id, innerCt);

            var lineNo = 0;
            foreach (var line in prepared)
            {
                lineNo++;
                await _repo.InsertPurchaseRequestDetailAsync(
                    id, lineNo, line.MaterialId, line.SupplierId,
                    line.Qty, line.Price, line.LineAmount, line.Note, innerCt);
            }

            return (await _repo.GetPurchaseRequestByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    public Task<PurchaseRequestDetailDto> SubmitAsync(int id, CancellationToken ct = default) =>
        TransitionAsync(id, "Draft", "Submitted", null, ct);

    public Task<PurchaseRequestDetailDto> ApproveAsync(int id, CancellationToken ct = default) =>
        TransitionAsync(id, "Submitted", "Approved", null, ct);

    public Task<PurchaseRequestDetailDto> RejectAsync(int id, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new BusinessRuleException(ErrorCodes.ReasonRequired, "Rejection reason is required.");
        }

        return TransitionAsync(id, "Submitted", "Rejected", reason.Trim(), ct);
    }

    public Task<PurchaseRequestDetailDto> CancelAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var pr = await _repo.GetPurchaseRequestByIdAsync(id, innerCt)
                     ?? throw new NotFoundException("Purchase request not found.");

            if (pr.Status is not ("Draft" or "Submitted"))
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition, "Only Draft or Submitted requests can be cancelled.");
            }

            // Câu UPDATE có điều kiện trạng thái cũ, nên nó tự chặn được cuộc
            // đua — chỉ là không ai hỏi nó đổi được mấy dòng. Người khác duyệt
            // xen vào giữa lúc đọc và lúc ghi thì 0 dòng đổi, mà API vẫn trả
            // 200 kèm phiếu đang ở trạng thái Approved: báo thành công giả.
            var affected = await _repo.ChangePurchaseRequestStatusAsync(
                id, pr.Status, "Cancelled", _currentUser.UserId, null, null, _clock.UtcNow, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.InvalidStatusTransition,
                    "This purchase request was just changed by another user. Please reload and try again.");
            }

            return (await _repo.GetPurchaseRequestByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    /// <summary>
    /// Chuyển PR đã duyệt thành Đơn mua hàng (PO).
    /// Tự gom các dòng theo Nhà cung cấp đề xuất; dòng chưa chọn NCC sẽ dùng DefaultSupplierId.
    /// </summary>
    public Task<IReadOnlyList<PurchaseOrderDto>> ConvertToPurchaseOrdersAsync(
        int id, ConvertPrToPoInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync<IReadOnlyList<PurchaseOrderDto>>(async innerCt =>
        {
            var pr = await _repo.GetPurchaseRequestByIdAsync(id, innerCt)
                     ?? throw new NotFoundException("Purchase request not found.");

            if (pr.Status != "Approved")
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    "Only approved purchase requests can be converted into Purchase Orders (POs).");
            }

            if (pr.Lines.Count == 0)
            {
                throw new BusinessRuleException(ProcurementErrors.RequestEmpty, "Purchase request has no material lines.");
            }

            var grouped = pr.Lines
                .GroupBy(l => l.SuggestedSupplierId ?? input.DefaultSupplierId)
                .ToList();

            var today   = DateOnly.FromDateTime(_clock.UtcNow);
            var created = new List<PurchaseOrderDto>();

            foreach (var group in grouped)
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
                    .GroupBy(l => l.MaterialId)
                    .Select(mg => new PurchaseOrderLineInput(
                        mg.Key,
                        mg.Sum(x => x.RequestedQuantity),
                        mg.First().EstimatedUnitPrice,
                        mg.First().Note))
                    .ToList();

                var po = await _purchaseOrders.CreateAsync(
                    new SavePurchaseOrderRequest(
                        supplierName,
                        supplierCode,
                        pr.WarehouseId,
                        BinId: null,
                        OrderDate: today,
                        ExpectedDate: input.ExpectedDate ?? pr.RequiredDate,
                        Notes: $"Created from purchase request {pr.PrNumber}: {pr.Purpose}",
                        Lines: poLines,
                        SupplierId: supplierId,
                        SupplierEmail: supplierEmail),
                    innerCt);

                if (input.AutoSubmit)
                {
                    po = await _purchaseOrders.SubmitAsync(po.Id, innerCt);
                }

                created.Add(po);
            }

            var affected = await _repo.ChangePurchaseRequestStatusAsync(
                id, "Approved", "ConvertedToPO", _currentUser.UserId, null, created[0].Id, _clock.UtcNow, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.InvalidStatusTransition, "This purchase request was already processed by another user.");
            }

            return created;
        }, cancellationToken: ct);

    private Task<PurchaseRequestDetailDto> TransitionAsync(
        int id, string from, string to, string? reason, CancellationToken ct) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var pr = await _repo.GetPurchaseRequestByIdAsync(id, innerCt)
                     ?? throw new NotFoundException("Purchase request not found.");

            if (pr.Status != from)
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    $"Purchase request is currently in '{pr.StatusLabel}' status and cannot transition to '{to}'.");
            }

            var affected = await _repo.ChangePurchaseRequestStatusAsync(
                id, from, to, _currentUser.UserId, reason, null, _clock.UtcNow, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.InvalidStatusTransition, "Purchase request status was concurrently modified.");
            }

            return (await _repo.GetPurchaseRequestByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    private static void ValidateInput(SavePurchaseRequestInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Purpose))
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Please enter a purchase purpose.");
        }

        if (input.Lines.Count == 0)
        {
            throw new BusinessRuleException(ProcurementErrors.RequestEmpty, "Purchase request must contain at least one material.");
        }
    }

    private async Task<List<(int MaterialId, int? SupplierId, decimal Qty, decimal Price, decimal LineAmount, string? Note)>>
        PrepareLinesAsync(IReadOnlyList<PurchaseRequestLineInput> inputs, CancellationToken ct)
    {
        var list = new List<(int, int?, decimal, decimal, decimal, string?)>();

        foreach (var line in inputs)
        {
            if (line.RequestedQuantity <= 0)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Requested quantity must be greater than 0.");
            }

            var mat = await _materials.GetByIdAsync(line.MaterialId, ct)
                      ?? throw new NotFoundException("Material not found.");

            var price = line.EstimatedUnitPrice is >= 0 ? line.EstimatedUnitPrice.Value : mat.StandardPrice;
            list.Add((mat.Id, line.SuggestedSupplierId, line.RequestedQuantity, price,
                Math.Round(line.RequestedQuantity * price, 2), line.Note?.Trim()));
        }

        return list;
    }
}
