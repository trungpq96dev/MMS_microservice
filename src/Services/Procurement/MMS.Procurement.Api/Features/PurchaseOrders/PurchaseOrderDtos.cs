namespace MMS.Procurement.Features.PurchaseOrders;

// Kiện hàng dùng lại PackageDto của Dtos.Picking: cùng một thứ, chỉ khác lúc
// nhìn — lúc nhận hàng và lúc lấy hàng.

// ----------------------------------------------------------------- đầu vào --

/// <summary>Một dòng vật tư khi tạo hoặc sửa đơn mua (spec 9.2).</summary>
public sealed record PurchaseOrderLineInput(
    int MaterialId,
    decimal OrderedQuantity,
    decimal UnitPrice,
    string? Note);

/// <summary>Tạo hoặc sửa đơn mua. Sửa chỉ được khi đơn chưa gửi nhà cung cấp.</summary>
public sealed record SavePurchaseOrderRequest(
    string SupplierName,
    string? SupplierCode,
    int WarehouseId,
    int? BinId,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    string? Notes,
    IReadOnlyList<PurchaseOrderLineInput> Lines,
    int? SupplierId = null,
    string? SupplierEmail = null);

public sealed record CancelPurchaseOrderRequest(string Reason);

// ------------------------------------------------------------------ đầu ra --

public sealed record PurchaseOrderLineDto(
    int Id,
    int LineNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal OrderedQuantity,
    decimal ReceivedQuantity,
    decimal RemainingQuantity,
    decimal UnitPrice,
    decimal LineAmount,
    bool PackingRequired,
    decimal MasterMaterialSize,
    int PackageCount,
    string? Note);

public sealed record PurchaseOrderDto(
    int Id,
    string PONumber,
    int? SupplierId,
    string SupplierName,
    string? SupplierCode,
    string? SupplierEmail,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    int? BinId,
    string? BinCode,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    string Status,
    string StatusLabel,
    decimal TotalAmount,
    decimal ReceivedPercent,
    string? Notes,
    string? CancelReason,
    string CreatedByUserName,
    string CreatedByFullName,
    DateTime? SubmittedAt,
    DateTime? SentAt,
    DateTime? CompletedAt,
    DateTime CreatedAt,
    string RowVersion,
    IReadOnlyList<PurchaseOrderLineDto> Lines,
    string? CancelRejectedBecause = null);

/// <summary>Một dòng trong danh sách đơn mua; không kèm chi tiết.</summary>
public sealed record PurchaseOrderListItemDto(
    int Id,
    string PONumber,
    string SupplierName,
    string WarehouseCode,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    string Status,
    string StatusLabel,
    decimal TotalAmount,
    decimal ReceivedPercent,
    int LineCount,
    int CreatedByUserId = 0,
    string CreatedByFullName = "");

// ------------------------------------ Quản lý danh sách Nhận hàng (Header & Details) --

/// <summary>
/// Bộ lọc danh sách đơn mua. Mỗi cột text một thuộc tính riêng thay cho một ô
/// tìm kiếm gộp: ô gộp phải OR qua mọi cột nên quét toàn bảng.
/// </summary>
public sealed class PurchaseOrderFilter
{
    public string? Status { get; set; }
    public int? WarehouseId { get; set; }
    public int? CreatedByUserId { get; set; }

    public string? PoNumber { get; set; }
    public string? Supplier { get; set; }
    public string? CreatedBy { get; set; }
}
