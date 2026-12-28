namespace MMS.Requisition.Features.Budgets;

/// <summary>Kỳ ngân sách (bảng dbo.BudgetPeriods, spec 4.1).</summary>
public sealed class BudgetPeriod
{
    public int      Id { get; set; }
    public string   Code { get; set; } = string.Empty;
    public string   Name { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    /// <summary>Open hoặc Closed. Kỳ đã đóng thì không cho phát sinh giao dịch mới.</summary>
    public string   Status { get; set; } = "Open";

    public DateTime CreatedAt { get; set; }

    public bool IsOpen => Status == "Open";
}
