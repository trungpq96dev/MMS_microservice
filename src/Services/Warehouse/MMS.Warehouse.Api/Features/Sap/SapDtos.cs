namespace MMS.Warehouse.Features.Sap;

// ----------------------------------------------------------------- đầu vào --

/// <summary>Nạp một file SAP cho một kỳ (spec 12.1 bước 3).</summary>
/// <param name="PeriodCode">Mã kỳ dạng 2026-12; bỏ trống thì lấy kỳ của hôm nay.</param>
public sealed record ImportSapFileRequest(string? PeriodCode, string? Notes);

/// <summary>
/// Điều chỉnh của kế toán cho một vật tư lệch (spec 12.1 bước 7).
///
/// <paramref name="DepartmentId"/> và <paramref name="Amount"/> bắt buộc khi
/// cấp thêm ngân sách: tiền phải chảy vào một phòng ban cụ thể, không có khái
/// niệm "cấp chung".
/// </summary>
public sealed record CreateAdjustmentRequest(
    int MaterialId,
    string AdjustmentType,
    int? DepartmentId,
    int? BudgetPeriodId,
    decimal? Amount,
    string Reason);

/// <summary>Đóng kỳ kế toán (spec 12.1 bước 9).</summary>
public sealed record ClosePeriodRequest(string? Note);

/// <summary>Mở lại kỳ kế toán đã đóng (v2 Mục 3.10 · bắt buộc lý do).</summary>
public sealed record ReopenPeriodRequest(string Reason);

/// <summary>Tạo kỳ kế toán mới. Ngưỡng bỏ trống thì lấy mặc định OQ-09.</summary>
public sealed record CreatePeriodRequest(
    int Year,
    int Month,
    decimal? QuantityTolerance,
    decimal? AmountTolerancePercent,
    decimal? AmountToleranceAbsolute);

// ------------------------------------------------------------------ đầu ra --

public sealed record FiscalPeriodDto(
    int Id,
    string PeriodCode,
    int Year,
    int Month,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    string StatusLabel,
    decimal QuantityTolerance,
    decimal AmountTolerancePercent,
    decimal AmountToleranceAbsolute,
    DateTime? ClosedAt,
    string? ClosedByFullName,
    string? CloseNote,
    DateTime? ReopenedAt = null,
    string? ReopenedByFullName = null,
    string? ReopenReason = null);

public sealed record FiscalPeriodHistoryDto(
    int Id,
    int FiscalPeriodId,
    string PeriodCode,
    string Action,
    string? Reason,
    int PerformedByUserId,
    string PerformedByFullName,
    DateTime PerformedAt);

public sealed record SapImportBatchDto(
    int Id,
    string BatchNumber,
    int FiscalPeriodId,
    string PeriodCode,
    string PeriodStatus,
    string FileName,
    string FileFormat,
    int FileSizeBytes,
    string Status,
    string StatusLabel,
    int TotalRows,
    int ValidRows,
    int ErrorRows,
    int LastRunNumber,
    string ImportedByFullName,
    DateTime ImportedAt,
    string? Notes);

/// <summary>Một dòng của file, kèm lý do bị loại nếu có.</summary>
public sealed record SapImportDetailDto(
    int Id,
    int RowNumber,
    string? MaterialCode,
    string? MaterialName,
    string? WarehouseCode,
    decimal? QuantityIn,
    decimal? QuantityOut,
    decimal? Amount,
    decimal? AveragePrice,
    bool IsValid,
    string? ErrorMessage,
    string? RawLine);

/// <summary>Kết quả nạp file: lô nào, bao nhiêu dòng hỏng, hỏng ở đâu.</summary>
public sealed record SapImportResultDto(
    SapImportBatchDto Batch,
    IReadOnlyList<SapImportDetailDto> InvalidRows);

public sealed record ReconciliationRowDto(
    int Id,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string? UomCode,
    decimal MmsQuantityIn,
    decimal MmsQuantityOut,
    decimal MmsAmount,
    decimal? MmsAveragePrice,
    decimal SapQuantityIn,
    decimal SapQuantityOut,
    decimal SapAmount,
    decimal? SapAveragePrice,
    decimal QuantityDifference,
    decimal AmountDifference,
    decimal? PriceDifference,
    string ResultType,
    string ResultTypeLabel,
    bool WithinTolerance,
    bool IsResolved);

/// <summary>Tổng quan một lượt đối chiếu (spec 12.2 "Reconciliation Summary").</summary>
public sealed record ReconciliationSummaryDto(
    int BatchId,
    string BatchNumber,
    string PeriodCode,
    string PeriodStatus,
    int RunNumber,
    DateTime RunAt,
    int TotalMaterials,
    int MatchedCount,
    int QuantityMismatchCount,
    int PriceDifferenceCount,
    int BudgetDifferenceCount,
    int MissingInSapCount,
    int MissingInMmsCount,
    // Dòng lệch vượt ngưỡng và chưa có điều chỉnh: còn thì chưa đóng kỳ được.
    int BlockingCount,
    bool CanClosePeriod,
    IReadOnlyList<ReconciliationRowDto> Rows);

public sealed record AccountingAdjustmentDto(
    int Id,
    string AdjustmentNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string? DepartmentCode,
    string AdjustmentType,
    string AdjustmentTypeLabel,
    decimal? Amount,
    string Reason,
    long? BudgetTransactionId,
    string CreatedByFullName,
    DateTime CreatedAt);
