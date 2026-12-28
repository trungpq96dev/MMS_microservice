namespace MMS.Requisition.Features.Budgets;

/// <summary>
/// Ngân sách một phòng ban trong một kỳ (bảng dbo.DepartmentBudgets, spec 4.2).
/// Sáu con số spec yêu cầu phân biệt đều nằm ở đây.
/// </summary>
public sealed class DepartmentBudget
{
    public int     Id { get; set; }
    public int     DepartmentId { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public int     BudgetPeriodId { get; set; }
    public string? BudgetPeriodCode { get; set; }

    /// <summary>Ngân sách gốc được cấp.</summary>
    public decimal BudgetAmount { get; set; }

    /// <summary>Điều chỉnh cộng dồn, có thể âm.</summary>
    public decimal AdjustedAmount { get; set; }

    /// <summary>Đang giữ chỗ: đã trừ khi Leader approve nhưng chưa thực xuất.</summary>
    public decimal ReservedAmount { get; set; }

    /// <summary>Đã thực sự tiêu, chốt khi request hoàn tất.</summary>
    public decimal UsedAmount { get; set; }

    /// <summary>Đã hoàn trả lại ngân sách.</summary>
    public decimal RefundedAmount { get; set; }

    /// <summary>Cột tính sẵn trong database: gốc + điều chỉnh − giữ chỗ − đã dùng.</summary>
    public decimal AvailableAmount { get; set; }

    public DateTime  CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[]    RowVersion { get; set; } = [];
}
