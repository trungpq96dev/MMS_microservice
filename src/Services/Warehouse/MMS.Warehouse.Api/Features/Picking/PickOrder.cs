namespace MMS.Warehouse.Features.Picking;

/// <summary>Bản chụp của phiếu đã GPS duyệt, cộng với tiến độ lấy hàng của kho.</summary>
public sealed class PickOrder
{
    public int     Id { get; set; }
    public string  RequestNumber { get; set; } = string.Empty;

    public int     RequesterUserId { get; set; }
    public string? RequesterUserName { get; set; }
    public string? RequesterFullName { get; set; }

    public int     DepartmentId { get; set; }
    public string? DepartmentCode { get; set; }
    public string? DepartmentName { get; set; }
    public int?    AssignedLeaderUserId { get; set; }
    public int?    BackupLeaderUserId { get; set; }
    public int?    AssignedGpsUserId { get; set; }
    public string? LeaderUserName { get; set; }
    public string? LeaderFullName { get; set; }
    public DateTime? LeaderApprovedAt { get; set; }
    public DateTime? GpsApprovedAt { get; set; }
    public string? GpsDecision { get; set; }

    /// <summary>OQ-03: một request lấy hàng tại đúng một kho nguồn.</summary>
    public int     WarehouseId { get; set; }
    public string? WarehouseCode { get; set; }
    public string? WarehouseName { get; set; }

    public int     BudgetPeriodId { get; set; }
    public string? BudgetPeriodCode { get; set; }

    public DateTime  RequestDate { get; set; }
    public DateOnly? RequiredDate { get; set; }
    public string    Purpose { get; set; } = string.Empty;
    public string?   Notes { get; set; }

    public string  ApprovalStatus { get; set; } = PickOrderApproval.Draft;
    public string  FulfillmentStatus { get; set; } = PickOrderFulfillment.NotStarted;

    public decimal TotalAmount { get; set; }

    /// <summary>Phần chịu ngân sách: chỉ cộng dòng có BudgetRequired (spec 4.5).</summary>
    public decimal BudgetAmount { get; set; }

    public decimal IssuedAmount { get; set; }

    public DateTime? SubmittedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    /// <summary>Lý do hủy hoặc lý do đóng thiếu hàng (OQ-12).</summary>
    public string?   ClosingReason { get; set; }

    public DateTime  CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[]    RowVersion { get; set; } = [];

    /// <summary>Số dòng vật tư, đếm ở SQL cho màn hình danh sách.</summary>
    public int LineCount { get; set; }

    public List<PickOrderLine> Details { get; set; } = [];
}
