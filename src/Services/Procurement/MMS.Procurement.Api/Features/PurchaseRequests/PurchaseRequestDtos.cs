namespace MMS.Procurement.Features.PurchaseRequests;

// =========================================================== PURCHASE REQUESTS (PR) ==

/// <summary>
/// Bộ lọc danh sách đề nghị mua. Mỗi cột text một thuộc tính riêng thay cho
/// một ô tìm kiếm gộp: ô gộp phải OR qua nhiều cột nên quét toàn bảng.
/// </summary>
public sealed class PurchaseRequestFilter
{
    public string? Status { get; set; }
    public int? WarehouseId { get; set; }
    public int? RequesterUserId { get; set; }

    public string? PrNumber { get; set; }
    public string? Purpose { get; set; }
    public string? Requester { get; set; }
}

public sealed record PurchaseRequestLineInput(
    int MaterialId,
    int? SuggestedSupplierId,
    decimal RequestedQuantity,
    decimal? EstimatedUnitPrice,
    string? Note);

public sealed record SavePurchaseRequestInput(
    int WarehouseId,
    DateOnly? RequiredDate,
    string Purpose,
    string? Notes,
    IReadOnlyList<PurchaseRequestLineInput> Lines);

public sealed record RejectPurchaseRequestInput(string Reason);

public sealed record ConvertPrToPoInput(
    int? DefaultSupplierId,
    DateOnly? ExpectedDate,
    bool AutoSubmit = false);

public sealed record PurchaseRequestListItemDto(
    int Id,
    string PrNumber,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly? RequiredDate,
    string Purpose,
    string Status,
    string StatusLabel,
    decimal EstimatedAmount,
    string RequesterFullName,
    string? ApprovedByFullName,
    DateTime? ApprovedAt,
    int? ConvertedPurchaseOrderId,
    string? ConvertedPoNumber,
    int LineCount,
    DateTime CreatedAt);

public sealed record PurchaseRequestLineDto(
    int Id,
    int LineNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int? SuggestedSupplierId,
    string? SupplierCode,
    string? SupplierName,
    decimal RequestedQuantity,
    decimal EstimatedUnitPrice,
    decimal LineAmount,
    string? Note);

public sealed record PurchaseRequestDetailDto(
    int Id,
    string PrNumber,
    int RequesterUserId,
    string RequesterFullName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly? RequiredDate,
    string Purpose,
    string Status,
    string StatusLabel,
    decimal EstimatedAmount,
    string? ApprovedByFullName,
    DateTime? ApprovedAt,
    string? RejectionReason,
    int? ConvertedPurchaseOrderId,
    string? ConvertedPoNumber,
    string? Notes,
    DateTime CreatedAt,
    IReadOnlyList<PurchaseRequestLineDto> Lines);
