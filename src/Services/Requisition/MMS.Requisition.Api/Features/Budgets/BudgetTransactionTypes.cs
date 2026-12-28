namespace MMS.Requisition.Features.Budgets;

/// <summary>Loại giao dịch trong sổ cái ngân sách (dbo.BudgetTransactions).</summary>
public static class BudgetTransactionTypes
{
    /// <summary>Giữ chỗ khi Leader approve (spec 4.3).</summary>
    public const string Reserve = "Reserve";

    /// <summary>Chốt phần đã thực xuất khi request hoàn tất.</summary>
    public const string Consume = "Consume";

    /// <summary>Hoàn phần không dùng: GPS reject, hủy request, close short (OQ-01, OQ-12).</summary>
    public const string Refund = "Refund";

    /// <summary>Kế toán điều chỉnh ngân sách, có thể âm.</summary>
    public const string Adjustment = "Adjustment";
}
