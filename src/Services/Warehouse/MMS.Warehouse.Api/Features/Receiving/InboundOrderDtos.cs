namespace MMS.Warehouse.Features.Receiving;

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

/// <param name="ShortageReasonId">
/// Lý do nhận thiếu, chọn từ master dbo.ShortageReasons. Bắt buộc với dòng còn
/// thiếu khi đóng phiếu (<c>CloseShort</c>).
/// </param>
public sealed record ConfirmInboundReceiveLineInput(
    int DetailId,
    decimal ReceivedQuantity,
    decimal RejectedQuantity = 0,
    decimal DamagedQuantity = 0,
    string? DiscrepancyReason = null,
    int? ShortageReasonId = null);

/// <param name="CloseShort">
/// Đóng phiếu dù chưa nhận đủ, thay vì để ở PartiallyReceived chờ đợt sau. Chỉ
/// được bật khi mọi dòng còn thiếu đã có lý do.
/// </param>
public sealed record ConfirmInboundReceiveInput(
    DateOnly? ReceiptDate,
    int? BinId,
    string? Notes,
    IReadOnlyList<ConfirmInboundReceiveLineInput>? Lines,
    bool CloseShort = false);

public sealed record InboundOrderLineDto(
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

public sealed record InboundOrderApprovalDto(
    int Id,
    string ApprovalLevel,
    string ApproverUserName,
    string Decision,
    string? Comment,
    DateTime CreatedAt);

public sealed record InboundOrderDetailDto(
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
    IReadOnlyList<InboundOrderLineDto> Lines,
    IReadOnlyList<InboundOrderApprovalDto> Approvals,
    int? PurchaseOrderId = null,
    string? BinName = null,
    string? SupplierContactName = null,
    string? SupplierPhone = null,
    string? SupplierEmail = null,
    decimal TotalReceivedQuantity = 0,
    DateTime? SentAt = null,
    string? SentByFullName = null);
