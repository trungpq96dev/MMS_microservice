namespace MMS.Requisition.Features.Budgets;

/// <summary>
/// Một dòng sổ cái ngân sách (bảng dbo.BudgetTransactions).
/// Mọi thay đổi số dư đều phải có một dòng ở đây, nên số dư luôn đối soát được.
/// </summary>
public sealed class BudgetTransaction
{
    public long    Id { get; set; }
    public int     DepartmentBudgetId { get; set; }

    /// <summary>Xem <see cref="BudgetTransactionTypes"/>.</summary>
    public string  TransactionType { get; set; } = string.Empty;

    public decimal Amount { get; set; }
    public int?    IssueRequestId { get; set; }
    public string? RequestNumber { get; set; }
    public string? ReferenceNo { get; set; }
    public string? Reason { get; set; }

    /// <summary>Số khả dụng ngay sau giao dịch.</summary>
    public decimal BalanceAfter { get; set; }

    public int?     CreatedByUserId { get; set; }
    public string?  CreatedByUserName { get; set; }
    public DateTime CreatedAt { get; set; }
}
