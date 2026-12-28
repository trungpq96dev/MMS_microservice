namespace MMS.Procurement.Features.InboundRequests;

public interface IInboundRequestRepository
{
    Task<string> NextRequestNumberAsync(DateTime now, CancellationToken ct = default);

    Task<PagedResult<InboundRequestListItemDto>> SearchAsync(
        PagedQuery query, InboundRequestFilter filter, CancellationToken ct = default);

    Task<InboundRequestDetailDto?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<int> InsertAsync(
        string requestNumber, string inboundType, int requesterUserId, int departmentId,
        int warehouseId, int? binId, int? supplierId, int? purchaseOrderId, string? referencePoNumber,
        DateOnly? expectedDate, string purpose, string? notes,
        decimal totalQuantity, decimal totalAmount, DateTime now, CancellationToken ct = default);

    Task<int> UpdateAsync(
        int id, string inboundType, int warehouseId, int? binId, int? supplierId, int? purchaseOrderId,
        string? referencePoNumber, DateOnly? expectedDate, string purpose, string? notes,
        decimal totalQuantity, decimal totalAmount, CancellationToken ct = default);

    Task DeleteDetailsAsync(int inboundRequestId, CancellationToken ct = default);

    Task<int> InsertDetailAsync(
        int inboundRequestId, int lineNumber, int materialId, int? warehouseId, int? binId,
        decimal requestedQuantity, decimal unitCost, decimal lineAmount,
        bool packingRequired, decimal masterMaterialSize,
        string? note, CancellationToken ct = default);

    Task<int> ChangeApprovalStatusAsync(
        int id, string expectedStatus, string newStatus, string? closingReason, DateTime now,
        CancellationToken ct = default);

    Task<int> MarkSentAsync(int id, int sentByUserId, DateTime now, CancellationToken ct = default);

    /// <summary>Số liệu do kho báo. 0 dòng nghĩa là event cũ hơn bản đang giữ.</summary>
    Task<int> ApplyReceivedAsync(InboundRequestReceived e, long version, CancellationToken ct = default);

    Task SetLineReceivedAsync(int requestId, InboundRequestLineReceived line, CancellationToken ct = default);

    Task RejectCancellationAsync(int id, string? because, CancellationToken ct = default);
}
