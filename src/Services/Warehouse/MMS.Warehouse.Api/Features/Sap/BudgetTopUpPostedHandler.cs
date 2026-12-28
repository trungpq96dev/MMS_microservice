namespace MMS.Warehouse.Features.Sap;

/// <summary>Requisition báo đã ghi khoản bổ sung ngân sách hay chưa.</summary>
public sealed class BudgetTopUpPostedHandler(IUnitOfWork uow) : IIntegrationEventHandler<BudgetTopUpPosted>
{
    public Task HandleAsync(BudgetTopUpPosted e, MessageContext context, CancellationToken ct) =>
        e.Error is null
            ? uow.ExecuteAsync(
                "UPDATE dbo.AccountingAdjustments SET BudgetTransactionId = @BudgetTransactionId WHERE Id = @AdjustmentId;",
                new { e.AdjustmentId, e.BudgetTransactionId }, ct)
            : uow.ExecuteAsync(
                """
                UPDATE r SET IsResolved = 0
                FROM dbo.ReconciliationResults r
                JOIN dbo.AccountingAdjustments a ON a.ReconciliationResultId = r.Id
                WHERE a.Id = @AdjustmentId;

                UPDATE dbo.AccountingAdjustments
                SET FailedReason = LEFT(@Error, 500), Reason = LEFT(Reason + N' [NOT POSTED: ' + @Error + N']', 500)
                WHERE Id = @AdjustmentId;
                """, new { e.AdjustmentId, e.Error }, ct);
}
