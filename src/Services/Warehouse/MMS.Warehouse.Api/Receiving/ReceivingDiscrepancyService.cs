namespace MMS.Warehousing.Receiving;

/// <summary>
/// Quản lý ghi nhận sai lệch / hàng hỏng khi nhận hàng (PO, Inbound Request, Transfer)
/// theo chuẩn v2 Mục 3.1, 3.2, 3.6: hàng hỏng / từ chối KHÔNG cộng vào tồn khả dụng.
/// </summary>
public sealed class ReceivingDiscrepancyService
{
    public const string SourcePurchaseOrder  = "PurchaseOrder";
    public const string SourceInboundRequest = "InboundRequest";
    public const string SourceStockTransfer  = "StockTransfer";

    private readonly IQualityExceptionRepository _repo;
    private readonly IPurchasingRepository       _orders;
    private readonly IInboundRequestRepository   _inbounds;
    private readonly IUnitOfWork                 _uow;
    private readonly ICurrentUser                _currentUser;
    private readonly IAuditService               _audit;
    private readonly IDateTimeProvider           _clock;

    public ReceivingDiscrepancyService(
        IQualityExceptionRepository repo,
        IPurchasingRepository orders,
        IInboundRequestRepository inbounds,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock)
    {
        _repo        = repo;
        _orders      = orders;
        _inbounds    = inbounds;
        _uow         = uow;
        _currentUser = currentUser;
        _audit       = audit;
        _clock       = clock;
    }

    public Task<IReadOnlyList<ReceivingDiscrepancyDto>> GetBySourceAsync(
        string sourceType, int sourceId, CancellationToken ct = default) =>
        _repo.GetDiscrepanciesBySourceAsync(sourceType, sourceId, ct);

    public Task<ReceivingDiscrepancyDto> RecordForPurchaseOrderAsync(
        int purchaseOrderId, RecordReceivingDiscrepancyRequest input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            ValidateInput(input);

            var po = await _orders.GetByIdAsync(purchaseOrderId, innerCt)
                     ?? throw new NotFoundException("Purchase order not found.");

            if (po.Status is not (PurchaseOrderStatuses.Sent or PurchaseOrderStatuses.PartiallyReceived))
            {
                throw new BusinessRuleException(
                    ErrorCodes.PoNotReceivable,
                    $"Purchase order {po.PONumber} is in '{PurchaseOrderStatuses.Label(po.Status)}' status and cannot record receiving discrepancies.");
            }

            if (po.Details.All(d => d.MaterialId != input.MaterialId))
            {
                throw new BusinessRuleException(
                    ErrorCodes.PackageWrongMaterial,
                    "The material for this discrepancy does not belong to this purchase order.");
            }

            var now = _clock.UtcNow;

            if (input.PackageId.HasValue && input.DamagedQuantity > 0)
            {
                await _repo.MarkPackageDamagedAsync(input.PackageId.Value, now, innerCt);
            }

            var id = await _repo.InsertDiscrepancyAsync(
                SourcePurchaseOrder, po.Id, po.PONumber, input.SourceDetailId,
                input.MaterialId, po.WarehouseId, input.PackageId,
                input.ExpectedQuantity, input.AcceptedQuantity, input.RejectedQuantity, input.DamagedQuantity,
                input.Reason.Trim(), _currentUser.UserId!.Value, _currentUser.DeviceId, now, innerCt);

            await _audit.LogAsync(
                AuditActions.ReceivingDiscrepancy, AuditEntityTypes.PurchaseOrder, po.Id,
                newValue: new
                {
                    discrepancyId = id,
                    po.PONumber,
                    input.MaterialId,
                    input.ExpectedQuantity,
                    input.AcceptedQuantity,
                    input.RejectedQuantity,
                    input.DamagedQuantity,
                    reason = input.Reason.Trim(),
                },
                description: $"Recorded receiving discrepancy/damage for PO {po.PONumber} (Damaged: {input.DamagedQuantity:N0}, Rejected: {input.RejectedQuantity:N0}): {input.Reason.Trim()}",
                cancellationToken: innerCt);

            var rows = await _repo.GetDiscrepanciesBySourceAsync(SourcePurchaseOrder, po.Id, innerCt);
            return rows.First(r => r.Id == id);
        }, cancellationToken: ct);

    public Task<ReceivingDiscrepancyDto> RecordForInboundRequestAsync(
        int inboundRequestId, RecordReceivingDiscrepancyRequest input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            ValidateInput(input);

            var req = await _inbounds.GetByIdAsync(inboundRequestId, innerCt)
                      ?? throw new NotFoundException("Inbound request not found.");

            if (req.ApprovalStatus is not (PurchaseOrderStatuses.Sent or PurchaseOrderStatuses.PartiallyReceived))
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    "Discrepancies can only be recorded for inbound requests sent to the supplier.");
            }

            if (req.Lines.All(l => l.MaterialId != input.MaterialId))
            {
                throw new BusinessRuleException(
                    ErrorCodes.PackageWrongMaterial,
                    "The material for this discrepancy does not belong to this inbound request.");
            }

            var now = _clock.UtcNow;

            var id = await _repo.InsertDiscrepancyAsync(
                SourceInboundRequest, req.Id, req.RequestNumber, input.SourceDetailId,
                input.MaterialId, req.WarehouseId, input.PackageId,
                input.ExpectedQuantity, input.AcceptedQuantity, input.RejectedQuantity, input.DamagedQuantity,
                input.Reason.Trim(), _currentUser.UserId!.Value, _currentUser.DeviceId, now, innerCt);

            await _audit.LogAsync(
                AuditActions.ReceivingDiscrepancy, AuditEntityTypes.InboundRequest, req.Id,
                newValue: new
                {
                    discrepancyId = id,
                    req.RequestNumber,
                    input.MaterialId,
                    input.AcceptedQuantity,
                    input.RejectedQuantity,
                    input.DamagedQuantity,
                    reason = input.Reason.Trim(),
                },
                description: $"Recorded receiving discrepancy/damage for inbound request {req.RequestNumber}: {input.Reason.Trim()}",
                cancellationToken: innerCt);

            var rows = await _repo.GetDiscrepanciesBySourceAsync(SourceInboundRequest, req.Id, innerCt);
            return rows.First(r => r.Id == id);
        }, cancellationToken: ct);

    private static void ValidateInput(RecordReceivingDiscrepancyRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.Reason))
        {
            throw new BusinessRuleException(
                ErrorCodes.ReasonRequired, "Reason for discrepancy / damaged goods is required.");
        }

        if (input.ExpectedQuantity < 0 || input.AcceptedQuantity < 0 || input.RejectedQuantity < 0 || input.DamagedQuantity < 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, "Quantities cannot be negative.");
        }

        if (input.RejectedQuantity == 0 && input.DamagedQuantity == 0 && input.AcceptedQuantity == input.ExpectedQuantity)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, "Enter at least one discrepancy value (Damaged, Rejected, or Shortage vs. expected).");
        }
    }
}
