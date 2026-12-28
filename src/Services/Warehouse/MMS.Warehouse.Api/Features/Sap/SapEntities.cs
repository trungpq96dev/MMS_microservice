namespace MMS.Warehouse.Features.Sap;

/// <summary>Một kỳ kế toán theo tháng (spec 12.1).</summary>
public sealed class FiscalPeriod
{
    public int Id { get; set; }

    /// <summary>Dạng 2026-12.</summary>
    public string PeriodCode { get; set; } = string.Empty;

    public int Year { get; set; }

    public int Month { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public string Status { get; set; } = string.Empty;

    /// <summary>Lệch số lượng cho phép khi đóng kỳ. Mặc định 0 (OQ-09).</summary>
    public decimal QuantityTolerance { get; set; }

    public decimal AmountTolerancePercent { get; set; }

    public decimal AmountToleranceAbsolute { get; set; }

    public DateTime? ClosedAt { get; set; }

    public int? ClosedByUserId { get; set; }

    public string? ClosedByFullName { get; set; }

    public string? CloseNote { get; set; }

    public DateTime? ReopenedAt { get; set; }

    public int? ReopenedByUserId { get; set; }

    public string? ReopenedByFullName { get; set; }

    public string? ReopenReason { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[]? RowVersion { get; set; }

    public bool IsClosed => Status == FiscalPeriodStatuses.Closed;
}

/// <summary>Lịch sử đóng / mở lại kỳ kế toán (v2 Mục 3.10).</summary>
public sealed class FiscalPeriodHistory
{
    public int Id { get; set; }
    public int FiscalPeriodId { get; set; }
    public string PeriodCode { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public int PerformedByUserId { get; set; }
    public string PerformedByFullName { get; set; } = string.Empty;
    public DateTime PerformedAt { get; set; }
}

/// <summary>Một lần nạp file SAP.</summary>
public sealed class SapImportBatch
{
    public int Id { get; set; }

    public string BatchNumber { get; set; } = string.Empty;

    public int FiscalPeriodId { get; set; }

    public string? PeriodCode { get; set; }

    public string? PeriodStatus { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string FileFormat { get; set; } = string.Empty;

    public int FileSizeBytes { get; set; }

    public string Status { get; set; } = string.Empty;

    public int TotalRows { get; set; }

    public int ValidRows { get; set; }

    public int ErrorRows { get; set; }

    /// <summary>Lượt đối chiếu gần nhất; chạy lại sau điều chỉnh thì tăng 1.</summary>
    public int LastRunNumber { get; set; }

    public int ImportedByUserId { get; set; }

    public string? ImportedByFullName { get; set; }

    public DateTime ImportedAt { get; set; }

    public string? Notes { get; set; }

    public byte[]? RowVersion { get; set; }
}

/// <summary>Một dòng trong file SAP, kể cả dòng hỏng.</summary>
public sealed class SapImportDetail
{
    public int Id { get; set; }

    public int SapImportBatchId { get; set; }

    /// <summary>Số dòng trong file, tính cả dòng tiêu đề (spec 12.3).</summary>
    public int RowNumber { get; set; }

    public string? MaterialCode { get; set; }

    public int? MaterialId { get; set; }

    public string? MaterialName { get; set; }

    public string? WarehouseCode { get; set; }

    public int? WarehouseId { get; set; }

    public decimal? QuantityIn { get; set; }

    public decimal? QuantityOut { get; set; }

    public decimal? Amount { get; set; }

    public decimal? AveragePrice { get; set; }

    public bool IsValid { get; set; }

    public string? ErrorMessage { get; set; }

    public string? RawLine { get; set; }
}

/// <summary>Kết luận đối chiếu cho một vật tư trong một lượt chạy.</summary>
public sealed class ReconciliationResult
{
    public int Id { get; set; }

    public int SapImportBatchId { get; set; }

    public int RunNumber { get; set; }

    public int MaterialId { get; set; }

    public string? MaterialCode { get; set; }

    public string? MaterialName { get; set; }

    public string? UomCode { get; set; }

    public decimal MmsQuantityIn { get; set; }

    public decimal MmsQuantityOut { get; set; }

    public decimal MmsAmount { get; set; }

    public decimal? MmsAveragePrice { get; set; }

    public decimal SapQuantityIn { get; set; }

    public decimal SapQuantityOut { get; set; }

    public decimal SapAmount { get; set; }

    public decimal? SapAveragePrice { get; set; }

    public decimal QuantityDifference { get; set; }

    public decimal AmountDifference { get; set; }

    public decimal? PriceDifference { get; set; }

    public string ResultType { get; set; } = string.Empty;

    public bool WithinTolerance { get; set; }

    public bool IsResolved { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>Một điều chỉnh của kế toán sau khi đối chiếu.</summary>
public sealed class AccountingAdjustment
{
    public int Id { get; set; }

    public string AdjustmentNumber { get; set; } = string.Empty;

    public int SapImportBatchId { get; set; }

    public int? ReconciliationResultId { get; set; }

    public int MaterialId { get; set; }

    public string? MaterialCode { get; set; }

    public string? MaterialName { get; set; }

    public int? DepartmentId { get; set; }

    public string? DepartmentCode { get; set; }

    public string AdjustmentType { get; set; } = string.Empty;

    public decimal? Amount { get; set; }

    public string Reason { get; set; } = string.Empty;

    public long? BudgetTransactionId { get; set; }

    public int CreatedByUserId { get; set; }

    public string? CreatedByUserName { get; set; }

    public string? CreatedByFullName { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>Số liệu MMS gom theo vật tư trong một kỳ, để đem so với SAP.</summary>
public sealed class MmsPeriodTotal
{
    public int MaterialId { get; set; }

    public string MaterialCode { get; set; } = string.Empty;

    public string MaterialName { get; set; } = string.Empty;

    public string? UomCode { get; set; }

    public bool BudgetRequired { get; set; }

    public decimal QuantityIn { get; set; }

    public decimal QuantityOut { get; set; }

    public decimal Amount { get; set; }
}
