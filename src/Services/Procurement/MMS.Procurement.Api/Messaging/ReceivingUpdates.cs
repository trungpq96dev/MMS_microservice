namespace MMS.Procurement.Messaging;

/// <summary>Cập nhật đơn mua và phiếu nhập theo những gì kho báo về.</summary>
public sealed class ReceivingUpdates(
    IPurchaseOrderRepository orders,
    IInboundRequestRepository inbounds,
    IMonthlyPlanRepository plans,
    IAuditService audit,
    IDateTimeProvider clock,
    MessageActor actor) :
    IIntegrationEventHandler<PurchaseOrderReceived>,
    IIntegrationEventHandler<InboundRequestReceived>,
    IIntegrationEventHandler<ReceivingCancelDecided>
{
    public async Task HandleAsync(PurchaseOrderReceived e, MessageContext context, CancellationToken ct)
    {
        if (await orders.ApplyReceivedAsync(e.OrderId, e.Status, e.At, context.Sequence, ct) == 0)
        {
            return; // đã có bản mới hơn
        }

        foreach (var line in e.Lines)
        {
            await orders.SetLineReceivedAsync(e.OrderId, line, ct);
        }
    }

    public async Task HandleAsync(InboundRequestReceived e, MessageContext context, CancellationToken ct)
    {
        if (await inbounds.ApplyReceivedAsync(e, context.Sequence, ct) == 0)
        {
            return;
        }

        foreach (var line in e.Lines)
        {
            await inbounds.SetLineReceivedAsync(e.RequestId, line, ct);
        }

        // Phiếu đã hủy mà tin nhận hàng đến sau: phần đã nhận vẫn tính vào kế hoạch.
        await plans.SyncInboundLinksAsync(e.RequestId, ct);
    }

    public async Task HandleAsync(ReceivingCancelDecided e, MessageContext context, CancellationToken ct)
    {
        actor.Set(e.Actor);

        var isOrder = e.DocumentType == ReceivingDocuments.PurchaseOrder;

        if (!e.Accepted)
        {
            await (isOrder
                ? orders.RejectCancellationAsync(e.DocumentId, e.RejectedBecause, ct)
                : inbounds.RejectCancellationAsync(e.DocumentId, e.RejectedBecause, ct));
        }
        else
        {
            var affected = isOrder
                ? await orders.ChangeStatusAsync(
                    e.DocumentId, PurchaseOrderStatuses.CancelRequested, PurchaseOrderStatuses.Cancelled, clock.UtcNow, e.Reason, ct)
                : await inbounds.ChangeApprovalStatusAsync(
                    e.DocumentId, PurchaseOrderStatuses.CancelRequested, InboundRequestStatuses.Cancelled, e.Reason, clock.UtcNow, ct);

            if (affected == 0)
            {
                throw new InvalidOperationException($"{e.DocumentType} #{e.DocumentId} không ở trạng thái chờ hủy.");
            }

            if (isOrder)
            {
                // Trả phần đã đặt về cho kế hoạch tháng, nếu không dòng ấy không lập lại PO được (E34).
                await plans.ReleaseOrderLinksForOrderAsync(e.DocumentId, ct);
            }
            else
            {
                await plans.SyncInboundLinksAsync(e.DocumentId, ct);
            }
        }

        await audit.LogAsync(
            AuditActions.Cancel, isOrder ? AuditEntityTypes.PurchaseOrder : AuditEntityTypes.InboundRequest, e.DocumentId,
            newValue: new { e.Accepted, e.Reason, e.RejectedBecause },
            description: e.Accepted ? "Warehouse confirmed the cancellation" : $"Warehouse declined to cancel: {e.RejectedBecause}",
            cancellationToken: ct);
    }
}
