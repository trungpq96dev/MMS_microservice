namespace MMS.Requisition.Messaging;

/// <summary>Phản ứng với những gì xảy ra ở kho: tiến độ, xuất hàng, trả lời hủy.</summary>
public sealed class IssueFulfillment(
    IIssueRequestRepository requests,
    BudgetService budget,
    IAuditService audit,
    IDateTimeProvider clock,
    MessageActor actor) :
    IIntegrationEventHandler<PickingProgressChanged>,
    IIntegrationEventHandler<GoodsIssued>,
    IIntegrationEventHandler<IssueCancelDecided>
{
    public Task HandleAsync(PickingProgressChanged e, MessageContext context, CancellationToken ct) =>
        requests.ApplyProgressAsync(e.RequestId, e.FulfillmentStatus, context.Sequence, clock.UtcNow, ct);

    /// <summary>
    /// Quyết toán: phần thực xuất chuyển từ giữ chỗ sang đã dùng, phần còn lại
    /// trả về phòng ban. Hai khoản cộng lại đúng bằng số đã giữ chỗ.
    /// </summary>
    public async Task HandleAsync(GoodsIssued e, MessageContext context, CancellationToken ct)
    {
        actor.Set(e.Actor);

        var request = await LockAsync(e.RequestId, ct);

        // Inbox đã lọc message lặp; tới đây mà phiếu đã xong là kho xuất hai lần.
        if (request.FulfillmentStatus == FulfillmentStatuses.Completed)
        {
            throw new InvalidOperationException(
                $"Phiếu {request.RequestNumber} đã quyết toán nhưng lại nhận {e.TransactionNumber}.");
        }

        var issued  = e.Lines.ToDictionary(l => l.RequestLineId, l => l.Quantity);
        var details = await requests.GetDetailsAsync(request.Id, ct);

        decimal totalAmount = 0, budgetAmount = 0;

        foreach (var line in details)
        {
            if (!issued.Remove(line.Id, out var quantity))
            {
                continue;
            }

            await requests.SetIssuedQuantityAsync(request.Id, line.Id, quantity, e.IssuedAt, ct);

            var amount = decimal.Round(quantity * line.UnitPrice, 2);
            totalAmount += amount;

            if (line.BudgetRequired)
            {
                budgetAmount += amount;
            }
        }

        if (issued.Count > 0)
        {
            throw new InvalidOperationException(
                $"{e.TransactionNumber} có dòng không thuộc phiếu {request.RequestNumber}.");
        }

        await budget.ConsumeAsync(request, budgetAmount, ct, settlement: true);
        await budget.RefundAsync(request, request.BudgetAmount - budgetAmount,
            $"Refunded unissued balance for request {request.RequestNumber}", ct, settlement: true);

        await requests.ChangeFulfillmentStatusAsync(
            request.Id, request.FulfillmentStatus, FulfillmentStatuses.Completed,
            totalAmount, e.IssuedAt, e.IsShortClosed ? e.ClosingReason : null, clock.UtcNow, ct);

        await audit.LogAsync(
            e.IsShortClosed ? AuditActions.CloseShort : AuditActions.CompleteIssue,
            AuditEntityTypes.IssueRequest, request.Id,
            newValue: new { e.TransactionNumber, totalAmount, budgetAmount, refunded = request.BudgetAmount - budgetAmount },
            description: $"Settled budget for request {request.RequestNumber} from {e.TransactionNumber}",
            cancellationToken: ct);
    }

    public async Task HandleAsync(IssueCancelDecided e, MessageContext context, CancellationToken ct)
    {
        actor.Set(e.Actor);

        var request = await LockAsync(e.RequestId, ct);

        if (request.ApprovalStatus != ApprovalStatuses.CancelRequested)
        {
            throw new InvalidOperationException(
                $"Kho trả lời hủy cho phiếu {request.RequestNumber} đang ở {request.ApprovalStatus}.");
        }

        if (e.Accepted)
        {
            await budget.RefundAsync(request, request.BudgetAmount,
                $"Budget refunded due to cancellation of request {request.RequestNumber}", ct, settlement: true);
        }

        await requests.ChangeApprovalStatusAsync(
            request.Id, ApprovalStatuses.CancelRequested,
            e.Accepted ? ApprovalStatuses.Cancelled : ApprovalStatuses.GpsApproved,
            e.Accepted ? e.Reason : null, clock.UtcNow, ct);

        await requests.SetCancelStateAsync(request.Id, null, e.Accepted ? null : e.RejectedBecause, ct);

        await audit.LogAsync(
            AuditActions.Cancel, AuditEntityTypes.IssueRequest, request.Id,
            newValue: new { e.Accepted, e.Reason, e.RejectedBecause },
            description: e.Accepted
                ? $"Cancelled issue request {request.RequestNumber}"
                : $"Warehouse declined to cancel {request.RequestNumber}: {e.RejectedBecause}",
            cancellationToken: ct);
    }

    private async Task<IssueRequest> LockAsync(int id, CancellationToken ct) =>
        await requests.GetForUpdateAsync(id, ct)
        ?? throw new InvalidOperationException($"Không có phiếu #{id}.");
}
