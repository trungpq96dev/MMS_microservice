namespace MMS.Procurement.Features.PurchaseRequests;

public interface IPurchaseRequestRepository
{
    // --- Purchase Requests (PR) ---

    Task<string> NextPrNumberAsync(DateTime now, CancellationToken ct = default);

    Task<PagedResult<PurchaseRequestListItemDto>> SearchPurchaseRequestsAsync(
        PagedQuery query, PurchaseRequestFilter filter, CancellationToken ct = default);

    Task<PurchaseRequestDetailDto?> GetPurchaseRequestByIdAsync(int id, CancellationToken ct = default);

    Task<int> InsertPurchaseRequestAsync(
        string prNumber, int requesterUserId, int warehouseId, DateOnly? requiredDate,
        string purpose, string status, decimal estimatedAmount, string? notes, CancellationToken ct = default);

    Task<int> UpdatePurchaseRequestAsync(
        int id, int warehouseId, DateOnly? requiredDate, string purpose,
        decimal estimatedAmount, string? notes, CancellationToken ct = default);

    Task DeletePurchaseRequestDetailsAsync(int purchaseRequestId, CancellationToken ct = default);

    Task<int> InsertPurchaseRequestDetailAsync(
        int purchaseRequestId, int lineNumber, int materialId, int? suggestedSupplierId,
        decimal requestedQuantity, decimal estimatedUnitPrice, decimal lineAmount, string? note,
        CancellationToken ct = default);

    Task<int> ChangePurchaseRequestStatusAsync(
        int id, string fromStatus, string toStatus, int? actorUserId,
        string? reason, int? convertedPoId, DateTime now, CancellationToken ct = default);
}
