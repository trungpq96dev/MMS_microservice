namespace MMS.Procurement.Features.InboundRequests;

public sealed class InboundRequestRepository : IInboundRequestRepository
{
    private readonly IUnitOfWork _uow;

    public InboundRequestRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<string> NextRequestNumberAsync(DateTime now, CancellationToken ct = default)
    {
        const string prefix = "IN";
        var periodKey = now.ToString("yyyyMM");
        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D4}";
    }

    public async Task<PagedResult<InboundRequestListItemDto>> SearchAsync(
        PagedQuery query, InboundRequestFilter filter, CancellationToken ct = default)
    {
        var args = new
        {
            filter.ApprovalStatus,
            filter.ReceivingStatus,
            filter.InboundType,
            filter.DepartmentId,
            filter.WarehouseId,
            filter.SupplierId,
            filter.FromDate,
            filter.ToDate,
            filter.RequesterUserId,
            filter.ViewerUserId,
            AllowedApprovalStatuses = filter.AllowedApprovalStatuses is null
                ? null
                : string.Join(',', filter.AllowedApprovalStatuses),
            filter.RequestNumber,
            filter.PoNumber,
            filter.CreatedBy,
            filter.Material,
            Offset   = query.Offset,
            PageSize = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_InboundRequests_Search", args, ct);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<ListRow>()).Select(r => new InboundRequestListItemDto(
            r.Id, r.RequestNumber, r.InboundType, InboundRequestTypes.Label(r.InboundType),
            r.RequesterUserId, r.RequesterFullName, r.DepartmentId, r.DepartmentCode, r.DepartmentName,
            r.WarehouseId, r.WarehouseCode, r.WarehouseName, r.SupplierName, r.ReferencePoNumber,
            r.RequestDate, r.ExpectedDate, r.Purpose,
            r.ApprovalStatus, StatusLabel(r.ApprovalStatus),
            r.ReceivingStatus, ReceivingLabel(r.ReceivingStatus),
            r.TotalQuantity, r.TotalAmount, r.LineCount, r.CompletedAt,
            r.SupplierId, r.SupplierCode, r.PurchaseOrderId, r.TotalReceivedQuantity)).ToList();

        return new PagedResult<InboundRequestListItemDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<InboundRequestDetailDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_InboundRequests_GetById", new { Id = id }, ct);

        var h = await grid.ReadFirstOrDefaultAsync<HeaderRow>();
        if (h is null)
        {
            return null;
        }

        var lines = (await grid.ReadAsync<LineRow>()).Select(l => new InboundRequestLineDto(
            l.Id, l.LineNumber, l.MaterialId, l.MaterialCode, l.MaterialName, l.UomCode,
            l.RequestedQuantity, l.ReceivedQuantity, l.UnitCost, l.LineAmount,
            l.PackingRequired, l.MasterMaterialSize, l.LotId, l.LotNumber, l.Note,
            l.RejectedQuantity, l.DamagedQuantity,
            l.WarehouseId, l.WarehouseCode, l.WarehouseName,
            l.BinId, l.BinCode, l.BinName, l.CategoryName, l.MaterialExpiryDate,
            l.ShortageReasonId, l.ShortageReasonCode,
            l.ShortageReasonName, l.ShortageReasonNameVi)).ToList();

        var approvals = (await grid.ReadAsync<ApprovalRow>()).Select(a => new InboundApprovalDto(
            a.Id, a.ApprovalLevel, a.ApproverUserName, a.Decision, a.Comment, a.CreatedAt)).ToList();

        return new InboundRequestDetailDto(
            h.Id, h.RequestNumber, h.InboundType, InboundRequestTypes.Label(h.InboundType),
            h.RequesterUserId, h.RequesterFullName, h.DepartmentId, h.DepartmentCode, h.DepartmentName,
            h.WarehouseId, h.WarehouseCode, h.WarehouseName, h.BinId, h.BinCode,
            h.SupplierId, h.SupplierCode, h.SupplierName, h.ReferencePoNumber,
            h.RequestDate, h.ExpectedDate, h.Purpose, h.Notes,
            h.ApprovalStatus, StatusLabel(h.ApprovalStatus),
            h.ReceivingStatus, ReceivingLabel(h.ReceivingStatus),
            h.TotalQuantity, h.TotalAmount, h.SubmittedAt, h.CompletedAt,
            h.ReceivedByFullName, h.ClosingReason, h.CreatedAt,
            lines, approvals,
            h.PurchaseOrderId, h.BinName, h.SupplierContactName, h.SupplierPhone, h.SupplierEmail,
            h.TotalReceivedQuantity, h.SentAt, h.SentByFullName,
            h.CancelRejectedBecause);
    }

    public Task<int> InsertAsync(
        string requestNumber, string inboundType, int requesterUserId, int departmentId,
        int warehouseId, int? binId, int? supplierId, int? purchaseOrderId, string? referencePoNumber,
        DateOnly? expectedDate, string purpose, string? notes,
        decimal totalQuantity, decimal totalAmount, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_Insert",
            new
            {
                RequestNumber     = requestNumber,
                InboundType       = inboundType,
                RequesterUserId   = requesterUserId,
                DepartmentId      = departmentId,
                WarehouseId       = warehouseId,
                BinId             = binId,
                SupplierId        = supplierId,
                PurchaseOrderId   = purchaseOrderId,
                ReferencePoNumber = referencePoNumber,
                ExpectedDate      = expectedDate,
                Purpose           = purpose,
                Notes             = notes,
                TotalQuantity     = totalQuantity,
                TotalAmount       = totalAmount,
                Now               = now,
            }, ct);

    public Task<int> UpdateAsync(
        int id, string inboundType, int warehouseId, int? binId, int? supplierId, int? purchaseOrderId,
        string? referencePoNumber, DateOnly? expectedDate, string purpose, string? notes,
        decimal totalQuantity, decimal totalAmount, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_Update",
            new
            {
                Id                = id,
                InboundType       = inboundType,
                WarehouseId       = warehouseId,
                BinId             = binId,
                SupplierId        = supplierId,
                PurchaseOrderId   = purchaseOrderId,
                ReferencePoNumber = referencePoNumber,
                ExpectedDate      = expectedDate,
                Purpose           = purpose,
                Notes             = notes,
                TotalQuantity     = totalQuantity,
                TotalAmount       = totalAmount,
            }, ct);

    public Task DeleteDetailsAsync(int inboundRequestId, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync("dbo.usp_InboundRequests_DeleteDetails", new { InboundRequestId = inboundRequestId }, ct);

    public Task<int> InsertDetailAsync(
        int inboundRequestId, int lineNumber, int materialId, int? warehouseId, int? binId,
        decimal requestedQuantity, decimal unitCost, decimal lineAmount,
        bool packingRequired, decimal masterMaterialSize,
        string? note, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_InsertDetail",
            new
            {
                InboundRequestId   = inboundRequestId,
                LineNumber         = lineNumber,
                MaterialId         = materialId,
                WarehouseId        = warehouseId,
                BinId              = binId,
                RequestedQuantity  = requestedQuantity,
                UnitCost           = unitCost,
                LineAmount         = lineAmount,
                PackingRequired    = packingRequired,
                MasterMaterialSize = masterMaterialSize,
                Note               = note,
            }, ct);

    public Task<int> ChangeApprovalStatusAsync(
        int id, string expectedStatus, string newStatus, string? closingReason, DateTime now,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_ChangeApprovalStatus",
            new
            {
                Id             = id,
                ExpectedStatus = expectedStatus,
                NewStatus      = newStatus,
                ClosingReason  = closingReason,
                Now            = now,
            }, ct);

    public Task<int> MarkSentAsync(int id, int sentByUserId, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_MarkSent",
            new { Id = id, SentByUserId = sentByUserId, Now = now }, ct);

    private static string StatusLabel(string status) => status switch
    {
        "Draft"             => "Draft",
        "Submitted"         => "Submitted",
        "Sent"              => "Sent to Supplier",
        "PartiallyReceived" => "Partially Received",
        "Completed"         => "Completed",
        "Cancelled"         => "Cancelled",
        _                   => InboundRequestStatuses.Label(status),
    };

    private static string ReceivingLabel(string status) => status switch
    {
        "NotStarted"        => "Pending Receipt",
        "PartiallyReceived" => "Partially Received",
        "Completed"         => "Received",
        _                   => status,
    };

    private sealed class ListRow
    {
        public int      Id { get; set; }
        public string   RequestNumber { get; set; } = string.Empty;
        public string   InboundType { get; set; } = string.Empty;
        public int      RequesterUserId { get; set; }
        public string   RequesterFullName { get; set; } = string.Empty;
        public int      DepartmentId { get; set; }
        public string   DepartmentCode { get; set; } = string.Empty;
        public string   DepartmentName { get; set; } = string.Empty;
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public int?     SupplierId { get; set; }
        public string?  SupplierCode { get; set; }
        public string?  SupplierName { get; set; }
        public int?     PurchaseOrderId { get; set; }
        public string?  ReferencePoNumber { get; set; }
        public DateTime RequestDate { get; set; }
        public DateOnly? ExpectedDate { get; set; }
        public string   Purpose { get; set; } = string.Empty;
        public string   ApprovalStatus { get; set; } = string.Empty;
        public string   ReceivingStatus { get; set; } = string.Empty;
        public decimal  TotalQuantity { get; set; }
        public decimal  TotalReceivedQuantity { get; set; }
        public decimal  TotalAmount { get; set; }
        public int      LineCount { get; set; }
        public DateTime? CompletedAt { get; set; }
    }

    private sealed class HeaderRow
    {
        public string? CancelRejectedBecause { get; init; }
        public int      Id { get; set; }
        public string   RequestNumber { get; set; } = string.Empty;
        public string   InboundType { get; set; } = string.Empty;
        public int      RequesterUserId { get; set; }
        public string   RequesterFullName { get; set; } = string.Empty;
        public int      DepartmentId { get; set; }
        public string   DepartmentCode { get; set; } = string.Empty;
        public string   DepartmentName { get; set; } = string.Empty;
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public int?     BinId { get; set; }
        public string?  BinCode { get; set; }
        public string?  BinName { get; set; }
        public int?     SupplierId { get; set; }
        public string?  SupplierCode { get; set; }
        public string?  SupplierName { get; set; }
        public string?  SupplierContactName { get; set; }
        public string?  SupplierPhone { get; set; }
        public string?  SupplierEmail { get; set; }
        public int?     PurchaseOrderId { get; set; }
        public string?  ReferencePoNumber { get; set; }
        public DateTime RequestDate { get; set; }
        public DateOnly? ExpectedDate { get; set; }
        public string   Purpose { get; set; } = string.Empty;
        public string?  Notes { get; set; }
        public string   ApprovalStatus { get; set; } = string.Empty;
        public string   ReceivingStatus { get; set; } = string.Empty;
        public decimal  TotalQuantity { get; set; }
        public decimal  TotalReceivedQuantity { get; set; }
        public decimal  TotalAmount { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public DateTime? SentAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public string?  SentByFullName { get; set; }
        public string?  ReceivedByFullName { get; set; }
        public string?  ClosingReason { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    private sealed class LineRow
    {
        public int       Id { get; set; }
        public int       LineNumber { get; set; }
        public int       MaterialId { get; set; }
        public int       WarehouseId { get; set; }
        public string?   WarehouseCode { get; set; }
        public string?   WarehouseName { get; set; }
        public int?      BinId { get; set; }
        public string?   BinCode { get; set; }
        public string?   BinName { get; set; }
        public string    MaterialCode { get; set; } = string.Empty;
        public string    MaterialName { get; set; } = string.Empty;
        public string?   CategoryName { get; set; }
        public DateOnly? MaterialExpiryDate { get; set; }
        public string    UomCode { get; set; } = string.Empty;
        public decimal   RequestedQuantity { get; set; }
        public decimal   ReceivedQuantity { get; set; }
        public decimal   RejectedQuantity { get; set; }
        public decimal   DamagedQuantity { get; set; }
        public decimal   UnitCost { get; set; }
        public decimal   LineAmount { get; set; }
        public bool      PackingRequired { get; set; }
        public decimal   MasterMaterialSize { get; set; }
        public int?      LotId { get; set; }
        public string?   LotNumber { get; set; }
        public string?   Note { get; set; }
        public int?      ShortageReasonId { get; set; }
        public string?   ShortageReasonCode { get; set; }
        public string?   ShortageReasonName { get; set; }
        public string?   ShortageReasonNameVi { get; set; }
    }

    private sealed class ApprovalRow
    {
        public int      Id { get; set; }
        public string   ApprovalLevel { get; set; } = string.Empty;
        public string   ApproverUserName { get; set; } = string.Empty;
        public string   Decision { get; set; } = string.Empty;
        public string?  Comment { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public Task<int> ApplyReceivedAsync(InboundRequestReceived e, long version, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.InboundRequests
            SET ReceivingStatus  = @ReceivingStatus,
                WarehouseVersion = @version,
                ApprovalStatus   = CASE WHEN ApprovalStatus IN (N'CancelRequested', N'Cancelled') THEN ApprovalStatus ELSE @ReceivingStatus END,
                CompletedAt      = CASE WHEN @ReceivingStatus = N'Completed' THEN @At ELSE CompletedAt END,
                ReceivedByUserId = @UserId,
                UpdatedAt        = SYSUTCDATETIME()
            WHERE Id = @RequestId AND WarehouseVersion < @version;
            """, new { e.RequestId, e.ReceivingStatus, e.At, e.Actor.UserId, version }, ct);

    public Task SetLineReceivedAsync(int requestId, InboundRequestLineReceived line, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.InboundRequestDetails
            SET ReceivedQuantity = @ReceivedQuantity, RejectedQuantity = @RejectedQuantity, DamagedQuantity = @DamagedQuantity,
                LotId = @LotId, LotNumber = @LotNumber, ShortageReasonId = @ShortageReasonId
            WHERE Id = @LineId AND InboundRequestId = @requestId;
            """,
            new
            {
                line.LineId, line.ReceivedQuantity, line.RejectedQuantity, line.DamagedQuantity, line.LotId, line.LotNumber,
                line.ShortageReasonId, requestId
            }, ct);

    public Task RejectCancellationAsync(int id, string? because, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.InboundRequests
            SET ApprovalStatus = CASE WHEN ReceivingStatus = N'NotStarted' THEN N'Sent' ELSE ReceivingStatus END,
                CancelRejectedBecause = @because, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @id AND ApprovalStatus = N'CancelRequested';
            """, new { id, because }, ct);
}
