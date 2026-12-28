namespace MMS.Requisition.Messaging;

/// <summary>Ghi khoản bổ sung ngân sách do kế toán duyệt khi đối chiếu SAP, rồi báo lại kết quả.</summary>
public sealed class BudgetTopUpHandler(BudgetService budget, IOutbox outbox, MessageActor actor)
    : IIntegrationEventHandler<BudgetTopUpApproved>
{
    public async Task HandleAsync(BudgetTopUpApproved e, MessageContext context, CancellationToken ct)
    {
        actor.Set(e.Actor);

        try
        {
            var id = await budget.AdjustForReconciliationAsync(
                e.DepartmentId, e.BudgetPeriodId, e.Amount, e.Reason, e.AdjustmentNumber, ct);
            await outbox.EnqueueAsync(new BudgetTopUpPosted(e.AdjustmentId, id, null), ct);
        }
        catch (DomainException ex)
        {
            // Lỗi nghiệp vụ (chưa cấp ngân sách, kỳ đã đóng) xảy ra trước mọi lệnh
            // ghi: giao lại cũng vô ích, báo cho kế toán biết để xử lý.
            await outbox.EnqueueAsync(new BudgetTopUpPosted(e.AdjustmentId, null, ex.Message), ct);
        }
    }
}
