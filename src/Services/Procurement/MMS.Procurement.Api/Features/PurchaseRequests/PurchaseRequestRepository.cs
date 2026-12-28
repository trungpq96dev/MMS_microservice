namespace MMS.Procurement.Features.PurchaseRequests;

public sealed class PurchaseRequestRepository(
    IUnitOfWork uow)
    : IPurchaseRequestRepository
{
    private readonly IUnitOfWork _uow = uow;

    // --------------------------------------------------- Purchase Requests (PR)

    public async Task<string> NextPrNumberAsync(DateTime now, CancellationToken ct = default)
    {
        const string prefix = "PR";
        var periodKey = now.ToString("yyyyMM");
        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D4}";
    }

    public async Task<PagedResult<PurchaseRequestListItemDto>> SearchPurchaseRequestsAsync(
        PagedQuery query, PurchaseRequestFilter filter, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_PurchaseRequests_Search",
            new
            {
                Status          = filter.Status,
                WarehouseId     = filter.WarehouseId,
                RequesterUserId = filter.RequesterUserId,
                PrNumber        = filter.PrNumber,
                Purpose         = filter.Purpose,
                Requester       = filter.Requester,
                Offset          = query.Offset,
                PageSize        = query.PageSize,
            }, ct);

        var total = await grid.ReadSingleAsync<int>();
        var rows  = (await grid.ReadAsync<PrListRow>()).Select(r => new PurchaseRequestListItemDto(
            r.Id, r.PRNumber, r.WarehouseId, r.WarehouseCode, r.WarehouseName,
            r.RequiredDate, r.Purpose, r.Status, PrStatusLabel(r.Status),
            r.EstimatedAmount, r.RequesterFullName, r.ApprovedByFullName, r.ApprovedAt,
            r.ConvertedPurchaseOrderId, r.ConvertedPONumber, r.LineCount, r.CreatedAt)).ToList();

        return new PagedResult<PurchaseRequestListItemDto>(rows, query.Page, query.PageSize, total);
    }

    public async Task<PurchaseRequestDetailDto?> GetPurchaseRequestByIdAsync(int id, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_PurchaseRequests_GetById", new { Id = id }, ct);

        var h = await grid.ReadFirstOrDefaultAsync<PrHeaderRow>();
        if (h is null)
        {
            return null;
        }

        var lines = (await grid.ReadAsync<PrLineRow>()).Select(l => new PurchaseRequestLineDto(
            l.Id, l.LineNumber, l.MaterialId, l.MaterialCode, l.MaterialName, l.UomCode,
            l.SuggestedSupplierId, l.SupplierCode, l.SupplierName,
            l.RequestedQuantity, l.EstimatedUnitPrice, l.LineAmount, l.Note)).ToList();

        return new PurchaseRequestDetailDto(
            h.Id, h.PRNumber, h.RequesterUserId, h.RequesterFullName,
            h.WarehouseId, h.WarehouseCode, h.WarehouseName,
            h.RequiredDate, h.Purpose, h.Status, PrStatusLabel(h.Status),
            h.EstimatedAmount, h.ApprovedByFullName, h.ApprovedAt, h.RejectionReason,
            h.ConvertedPurchaseOrderId, h.ConvertedPONumber, h.Notes, h.CreatedAt, lines);
    }

    public Task<int> InsertPurchaseRequestAsync(
        string prNumber, int requesterUserId, int warehouseId, DateOnly? requiredDate,
        string purpose, string status, decimal estimatedAmount, string? notes, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PurchaseRequests_Insert",
            new
            {
                PRNumber        = prNumber,
                RequesterUserId = requesterUserId,
                WarehouseId     = warehouseId,
                RequiredDate    = requiredDate,
                Purpose         = purpose,
                Status          = status,
                EstimatedAmount = estimatedAmount,
                Notes           = notes,
            }, ct);

    public Task<int> UpdatePurchaseRequestAsync(
        int id, int warehouseId, DateOnly? requiredDate, string purpose,
        decimal estimatedAmount, string? notes, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PurchaseRequests_Update",
            new
            {
                Id              = id,
                WarehouseId     = warehouseId,
                RequiredDate    = requiredDate,
                Purpose         = purpose,
                EstimatedAmount = estimatedAmount,
                Notes           = notes,
            }, ct);

    public Task DeletePurchaseRequestDetailsAsync(int purchaseRequestId, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync(
            "dbo.usp_PurchaseRequests_DeleteDetails",
            new { PurchaseRequestId = purchaseRequestId }, ct);

    public Task<int> InsertPurchaseRequestDetailAsync(
        int purchaseRequestId, int lineNumber, int materialId, int? suggestedSupplierId,
        decimal requestedQuantity, decimal estimatedUnitPrice, decimal lineAmount, string? note,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PurchaseRequests_InsertDetail",
            new
            {
                PurchaseRequestId   = purchaseRequestId,
                LineNumber          = lineNumber,
                MaterialId          = materialId,
                SuggestedSupplierId = suggestedSupplierId,
                RequestedQuantity   = requestedQuantity,
                EstimatedUnitPrice  = estimatedUnitPrice,
                LineAmount          = lineAmount,
                Note                = note,
            }, ct);

    public Task<int> ChangePurchaseRequestStatusAsync(
        int id, string fromStatus, string toStatus, int? actorUserId,
        string? reason, int? convertedPoId, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PurchaseRequests_ChangeStatus",
            new
            {
                Id            = id,
                FromStatus    = fromStatus,
                ToStatus      = toStatus,
                ActorUserId   = actorUserId,
                Reason        = reason,
                ConvertedPoId = convertedPoId,
                Now           = now,
            }, ct);

    private static string PrStatusLabel(string status) => status switch
    {
        "Draft"         => "Draft",
        "Submitted"     => "Pending Approval",
        "Approved"      => "Approved",
        "Rejected"      => "Rejected",
        "ConvertedToPO" => "Converted to PO",
        "Cancelled"     => "Cancelled",
        _               => status,
    };

    // --- Dapper row models ---

    private sealed class PrListRow
    {
        public int      Id { get; set; }
        public string   PRNumber { get; set; } = string.Empty;
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public DateOnly? RequiredDate { get; set; }
        public string   Purpose { get; set; } = string.Empty;
        public string   Status { get; set; } = string.Empty;
        public decimal  EstimatedAmount { get; set; }
        public string   RequesterFullName { get; set; } = string.Empty;
        public string?  ApprovedByFullName { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public int?     ConvertedPurchaseOrderId { get; set; }
        public string?  ConvertedPONumber { get; set; }
        public int      LineCount { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    private sealed class PrHeaderRow
    {
        public int      Id { get; set; }
        public string   PRNumber { get; set; } = string.Empty;
        public int      RequesterUserId { get; set; }
        public string   RequesterFullName { get; set; } = string.Empty;
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public DateOnly? RequiredDate { get; set; }
        public string   Purpose { get; set; } = string.Empty;
        public string   Status { get; set; } = string.Empty;
        public decimal  EstimatedAmount { get; set; }
        public string?  ApprovedByFullName { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string?  RejectionReason { get; set; }
        public int?     ConvertedPurchaseOrderId { get; set; }
        public string?  ConvertedPONumber { get; set; }
        public string?  Notes { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    private sealed class PrLineRow
    {
        public int     Id { get; set; }
        public int     LineNumber { get; set; }
        public int     MaterialId { get; set; }
        public string  MaterialCode { get; set; } = string.Empty;
        public string  MaterialName { get; set; } = string.Empty;
        public string  UomCode { get; set; } = string.Empty;
        public int?    SuggestedSupplierId { get; set; }
        public string? SupplierCode { get; set; }
        public string? SupplierName { get; set; }
        public decimal RequestedQuantity { get; set; }
        public decimal EstimatedUnitPrice { get; set; }
        public decimal LineAmount { get; set; }
        public string? Note { get; set; }
    }
}
