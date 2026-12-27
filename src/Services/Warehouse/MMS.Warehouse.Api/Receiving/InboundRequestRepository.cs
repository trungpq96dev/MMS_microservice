namespace MMS.Warehousing.Receiving;

public sealed class InboundRequestRepository : IInboundRequestRepository
{
    private readonly IUnitOfWork _uow;

    public InboundRequestRepository(IUnitOfWork uow) => _uow = uow;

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
            h.TotalReceivedQuantity, h.SentAt, h.SentByFullName);
    }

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

    public Task LockAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync("dbo.usp_InboundRequests_Lock", new { Id = id }, ct);

    public Task<int> MarkLineReceivedAsync(
        int detailId, decimal receivedQuantity, int? lotId,
        decimal rejectedQuantity = 0, decimal damagedQuantity = 0, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_MarkLineReceived",
            new
            {
                DetailId         = detailId,
                ReceivedQuantity = receivedQuantity,
                LotId            = lotId,
                RejectedQuantity = rejectedQuantity,
                DamagedQuantity  = damagedQuantity,
            }, ct);

    public Task<int> SetLineShortageReasonAsync(
        int detailId, int? shortageReasonId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequestDetails_SetShortageReason",
            new { Id = detailId, ShortageReasonId = shortageReasonId }, ct);

    public Task<int> UpdateReceivingProgressAsync(
        int id, string newReceivingStatus, int receivedByUserId, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_UpdateReceivingProgress",
            new { Id = id, NewReceivingStatus = newReceivingStatus, ReceivedByUserId = receivedByUserId, Now = now }, ct);

    public Task<int> InsertExpectedPackageAsync(
        string packageNumber, int materialId, int warehouseId, int? binId,
        decimal quantity, DateTime createdAt, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_InsertExpectedPackage",
            new
            {
                PackageNumber = packageNumber,
                MaterialId    = materialId,
                WarehouseId   = warehouseId,
                BinId         = binId,
                Quantity      = quantity,
                CreatedAt     = createdAt,
            }, ct);

    public Task<decimal> ActivateExpectedPackagesAsync(
        string requestNumber, int materialId, int lotId, decimal acceptedQuantity,
        DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<decimal>(
            "dbo.usp_InboundRequests_ActivateExpectedPackages",
            new
            {
                RequestNumber    = requestNumber,
                MaterialId       = materialId,
                LotId            = lotId,
                AcceptedQuantity = acceptedQuantity,
                Now              = now,
            }, ct);

    public Task<int> CancelExpectedPackagesAsync(string requestNumber, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_CancelExpectedPackages",
            new { RequestNumber = requestNumber }, ct);

    public Task<int> InsertAvailablePackageAsync(
        string packageNumber, int materialId, int warehouseId, int? binId,
        int lotId, decimal quantity, DateTime receivedAt, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_InboundRequests_InsertAvailablePackage",
            new
            {
                PackageNumber = packageNumber,
                MaterialId    = materialId,
                WarehouseId   = warehouseId,
                BinId         = binId,
                LotId         = lotId,
                Quantity      = quantity,
                ReceivedAt    = receivedAt,
            }, ct);

    public async Task<IReadOnlyList<PackageDto>> GetPackagesAsync(string requestNumber, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<PkgRow>(
            "dbo.usp_InboundRequests_GetPackages", new { RequestNumber = requestNumber }, ct);

        return rows.Select(p => new PackageDto(
            p.Id, p.PackageNumber, p.MaterialId, p.MaterialCode, p.MaterialName,
            p.WarehouseCode, p.BinCode, p.LotNumber, p.LotReceiptDate,
            p.Quantity, p.Status, PackageStatuses.Label(p.Status))).ToList();
    }

    private static string StatusLabel(string status) => status switch
    {
        "Draft"             => "Draft",
        "Submitted"         => "Submitted",
        "Sent"              => "Sent to Supplier",
        "PartiallyReceived" => "Partially Received",
        "Completed"         => "Completed",
        "Cancelled"         => "Cancelled",
        _                   => ApprovalStatuses.Label(status),
    };

    private static string ReceivingLabel(string status) => status switch
    {
        "NotStarted"        => "Pending Receipt",
        "PartiallyReceived" => "Partially Received",
        "Completed"         => "Received",
        _                   => status,
    };

    private sealed class HeaderRow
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

    private sealed class PkgRow
    {
        public int       Id { get; set; }
        public string    PackageNumber { get; set; } = string.Empty;
        public int       MaterialId { get; set; }
        public string    MaterialCode { get; set; } = string.Empty;
        public string    MaterialName { get; set; } = string.Empty;
        public string    WarehouseCode { get; set; } = string.Empty;
        public string?   BinCode { get; set; }
        public string?   LotNumber { get; set; }
        public DateOnly? LotReceiptDate { get; set; }
        public decimal   Quantity { get; set; }
        public string    Status { get; set; } = string.Empty;
    }
}
