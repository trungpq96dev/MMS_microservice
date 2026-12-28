namespace MMS.Procurement.Features.InboundRequests;

public static class InboundRequestTypes
{
    public const string ReturnFromProduction = "ReturnFromProduction";
    public const string Sample               = "Sample";
    public const string EmergencyPurchase    = "EmergencyPurchase";
    public const string PurchaseOrder        = "PurchaseOrder";
    public const string Other                = "Other";

    public static readonly IReadOnlyList<string> All =
    [
        ReturnFromProduction, Sample, EmergencyPurchase, PurchaseOrder, Other,
    ];

    public static string Label(string type) => type switch
    {
        ReturnFromProduction => "Return from Production",
        Sample               => "Sample Receipt",
        EmergencyPurchase    => "Emergency Purchase",
        PurchaseOrder        => "Purchase Order Receipt",
        Other                => "Other Receipt",
        _                    => type,
    };
}

public sealed record InboundRequestLineInput(
    int MaterialId,
    decimal RequestedQuantity,
    decimal? UnitCost,
    string? Note);

public sealed record SaveInboundRequestInput(
    string? InboundType,
    int? WarehouseId,
    int? BinId,
    int? SupplierId,
    string? ReferencePoNumber,
    DateOnly? ExpectedDate,
    string? Purpose,
    string? Notes,
    IReadOnlyList<InboundRequestLineInput> Lines,
    int? PurchaseOrderId = null);

public sealed record InboundDecisionInput(string? Comment);

public sealed class InboundRequestFilter
{
    public string?   ApprovalStatus { get; set; }
    public string?   ReceivingStatus { get; set; }
    public string?   InboundType { get; set; }
    public int?      DepartmentId { get; set; }
    public int?      WarehouseId { get; set; }
    public int?      SupplierId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int?      RequesterUserId { get; set; }

    // Lọc theo từng cột, thay cho một ô tìm kiếm gộp: ô gộp phải OR qua mọi
    // cột nên càng nhiều dữ liệu càng chậm. Nhà cung cấp đã có select riêng.
    public string?   RequestNumber { get; set; }
    public string?   PoNumber { get; set; }
    public string?   CreatedBy { get; set; }
    public string?   Material { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyCollection<string>? AllowedApprovalStatuses { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public int? ViewerUserId { get; set; }
}

public sealed record InboundRequestListItemDto(
    int Id,
    string RequestNumber,
    string InboundType,
    string InboundTypeLabel,
    int RequesterUserId,
    string RequesterFullName,
    int DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string? SupplierName,
    string? ReferencePoNumber,
    DateTime RequestDate,
    DateOnly? ExpectedDate,
    string Purpose,
    string ApprovalStatus,
    string ApprovalStatusLabel,
    string ReceivingStatus,
    string ReceivingStatusLabel,
    decimal TotalQuantity,
    decimal TotalAmount,
    int LineCount,
    DateTime? CompletedAt,
    int? SupplierId = null,
    string? SupplierCode = null,
    int? PurchaseOrderId = null,
    decimal TotalReceivedQuantity = 0);

public sealed record InboundRequestLineDto(
    int Id,
    int LineNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal RequestedQuantity,
    decimal ReceivedQuantity,
    decimal UnitCost,
    decimal LineAmount,
    bool PackingRequired,
    decimal MasterMaterialSize,
    int? LotId,
    string? LotNumber,
    string? Note,
    decimal RejectedQuantity = 0,
    decimal DamagedQuantity = 0,
    int WarehouseId = 0,
    string? WarehouseCode = null,
    string? WarehouseName = null,
    int? BinId = null,
    string? BinCode = null,
    string? BinName = null,
    string? CategoryName = null,
    DateOnly? MaterialExpiryDate = null,
    // Lý do nhận thiếu chọn từ master (dbo.ShortageReasons).
    int? ShortageReasonId = null,
    string? ShortageReasonCode = null,
    string? ShortageReasonName = null,
    string? ShortageReasonNameVi = null);

public sealed record InboundApprovalDto(
    int Id,
    string ApprovalLevel,
    string ApproverUserName,
    string Decision,
    string? Comment,
    DateTime CreatedAt);

public sealed record InboundRequestDetailDto(
    int Id,
    string RequestNumber,
    string InboundType,
    string InboundTypeLabel,
    int RequesterUserId,
    string RequesterFullName,
    int DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    int? BinId,
    string? BinCode,
    int? SupplierId,
    string? SupplierCode,
    string? SupplierName,
    string? ReferencePoNumber,
    DateTime RequestDate,
    DateOnly? ExpectedDate,
    string Purpose,
    string? Notes,
    string ApprovalStatus,
    string ApprovalStatusLabel,
    string ReceivingStatus,
    string ReceivingStatusLabel,
    decimal TotalQuantity,
    decimal TotalAmount,
    DateTime? SubmittedAt,
    DateTime? CompletedAt,
    string? ReceivedByFullName,
    string? ClosingReason,
    DateTime CreatedAt,
    IReadOnlyList<InboundRequestLineDto> Lines,
    IReadOnlyList<InboundApprovalDto> Approvals,
    int? PurchaseOrderId = null,
    string? BinName = null,
    string? SupplierContactName = null,
    string? SupplierPhone = null,
    string? SupplierEmail = null,
    decimal TotalReceivedQuantity = 0,
    DateTime? SentAt = null,
    string? SentByFullName = null,
    string? CancelRejectedBecause = null);
