namespace MMS.Warehouse.Messaging;

/// <summary>Nhận lệnh từ Requisition: mở lệnh lấy hàng và trả lời yêu cầu hủy.</summary>
public sealed class PickOrderHandlers(
    IPickOrderRepository orders,
    IPickingRepository picking,
    IPickingNotifier notifier,
    IOutbox outbox,
    IAuditService audit,
    IDateTimeProvider clock,
    MessageActor actor,
    ILogger<PickOrderHandlers> logger) :
    IIntegrationEventHandler<IssueRequestApproved>,
    IIntegrationEventHandler<IssueCancelRequested>
{
    public async Task HandleAsync(IssueRequestApproved e, MessageContext context, CancellationToken ct)
    {
        if (!await orders.CreateAsync(e, ct))
        {
            logger.LogInformation("Bỏ qua lệnh lấy hàng {Number}: đã có hoặc đã hủy.", e.RequestNumber);
        }
    }

    /// <summary>
    /// Đọc lệnh là khóa dòng, nên từ đây tới commit không ai quét hay nhận phiên
    /// được. Chưa động tới hàng thì hủy, đã động thì từ chối kèm lý do.
    /// </summary>
    public async Task HandleAsync(IssueCancelRequested e, MessageContext context, CancellationToken ct)
    {
        actor.Set(e.Actor);

        var order    = await orders.GetByIdAsync(e.RequestId, ct);
        var rejected = order is null ? null : await WhyNotCancellableAsync(order, ct);

        if (order is null)
        {
            await orders.RememberCancelledAsync(e.RequestId, ct);
        }
        else if (rejected is null)
        {
            await orders.CancelAsync(order.Id, e.Reason, clock.UtcNow, ct);
            context.OnCommitted(() => notifier.BoardChangedAsync(order.Id, order.RequestNumber));
        }

        await outbox.EnqueueAsync(
            new IssueCancelDecided(e.RequestId, rejected is null, e.Reason, rejected, e.Actor), ct);

        await audit.LogAsync(
            AuditActions.Cancel, AuditEntityTypes.IssueRequest, e.RequestId,
            newValue: new { accepted = rejected is null, e.Reason, rejected },
            description: rejected is null
                ? $"Cancelled picking order {e.RequestNumber}"
                : $"Declined to cancel picking order {e.RequestNumber}: {rejected}",
            cancellationToken: ct);
    }

    private async Task<string?> WhyNotCancellableAsync(PickOrder order, CancellationToken ct)
    {
        if (await picking.GetTransactionByRequestAsync(order.Id, ct) is not null)
        {
            return "Stock has already been issued for this request.";
        }

        var scans = await picking.GetScansAsync(order.Id, includeVoided: false, ct);
        if (scans.Count > 0)
        {
            return $"{scans.Count} package(s) have already been scanned; please short-close it instead.";
        }

        var session = await picking.GetActiveSessionAsync(order.Id, ct);
        return session is null || session.ExpiresAt <= clock.UtcNow
            ? null
            : $"{session.ClaimedByFullName ?? "Someone"} is picking this request right now. Ask them to release it first.";
    }
}
