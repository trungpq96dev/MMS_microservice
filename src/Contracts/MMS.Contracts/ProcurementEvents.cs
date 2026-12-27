namespace MMS.Contracts;

public static class ReceivingDocuments
{
    public const string PurchaseOrder  = "PurchaseOrder";
    public const string InboundRequest = "InboundRequest";
}

/// <summary>Kiện hàng dự kiến về; mã đã in lên tem gửi nhà cung cấp.</summary>
public sealed record ExpectedPackage(
    string PackageNumber, int MaterialId, int WarehouseId, int? BinId, decimal Quantity);

public sealed record PurchaseOrderLineSent(
    int Id, int LineNumber, int MaterialId, decimal OrderedQuantity, decimal UnitPrice, decimal LineAmount,
    bool PackingRequired, decimal MasterMaterialSize, string? Note);

/// <summary>Procurement phát khi gửi đơn cho nhà cung cấp. Từ đây Warehouse sở hữu số đã nhận.</summary>
public sealed record PurchaseOrderSent(
    int Id, string PONumber, int? SupplierId, string SupplierName, string? SupplierCode, string? SupplierEmail,
    int WarehouseId, int? BinId, DateOnly OrderDate, DateOnly? ExpectedDate, decimal TotalAmount, string? Notes,
    int CreatedByUserId, DateTime? SubmittedAt, DateTime SentAt, DateTime CreatedAt,
    IReadOnlyList<PurchaseOrderLineSent> Lines, IReadOnlyList<ExpectedPackage> Packages) : IIntegrationEvent
{
    public static string RoutingKey => "procurement.purchase-order.sent";
}

public sealed record InboundRequestLineSent(
    int Id, int LineNumber, int MaterialId, int WarehouseId, int? BinId, decimal RequestedQuantity,
    decimal UnitCost, decimal LineAmount, bool PackingRequired, decimal MasterMaterialSize, string? Note);

/// <summary>Procurement phát khi gửi phiếu nhập không qua PO.</summary>
public sealed record InboundRequestSent(
    int Id, string RequestNumber, string InboundType, int RequesterUserId, int DepartmentId,
    int WarehouseId, int? BinId, int? SupplierId, int? PurchaseOrderId, string? ReferencePoNumber,
    DateTime RequestDate, DateOnly? ExpectedDate, string Purpose, string? Notes,
    decimal TotalQuantity, decimal TotalAmount, DateTime? SubmittedAt, DateTime SentAt, int SentByUserId,
    DateTime CreatedAt,
    IReadOnlyList<InboundRequestLineSent> Lines, IReadOnlyList<ExpectedPackage> Packages) : IIntegrationEvent
{
    public static string RoutingKey => "procurement.inbound-request.sent";
}

/// <summary>Procurement xin hủy chứng từ đã gửi; kho mới biết hàng đã về chưa.</summary>
public sealed record ReceivingCancelRequested(
    string DocumentType, int DocumentId, string Number, string? Reason, EventActor Actor) : IIntegrationEvent
{
    public static string RoutingKey => "procurement.receiving.cancel-requested";
}

public sealed record ReceivingCancelDecided(
    string DocumentType, int DocumentId, bool Accepted, string? Reason, string? RejectedBecause, EventActor Actor)
    : IIntegrationEvent
{
    public static string RoutingKey => "warehouse.receiving-cancel.decided";
}

/// <summary>Số lũy kế, không phải số của đợt: nhận lặp hay nhận trễ vẫn ra cùng kết quả.</summary>
public sealed record PurchaseOrderLineReceived(int LineId, decimal ReceivedQuantity, int PackageCount);

public sealed record PurchaseOrderReceived(
    int OrderId, string Status, DateTime At, IReadOnlyList<PurchaseOrderLineReceived> Lines, EventActor Actor)
    : IIntegrationEvent
{
    public static string RoutingKey => "warehouse.purchase-order.received";
}

public sealed record InboundRequestLineReceived(
    int LineId, decimal ReceivedQuantity, decimal RejectedQuantity, decimal DamagedQuantity,
    int? LotId, string? LotNumber, int? ShortageReasonId);

public sealed record InboundRequestReceived(
    int RequestId, string ReceivingStatus, DateTime At, IReadOnlyList<InboundRequestLineReceived> Lines, EventActor Actor)
    : IIntegrationEvent
{
    public static string RoutingKey => "warehouse.inbound-request.received";
}
