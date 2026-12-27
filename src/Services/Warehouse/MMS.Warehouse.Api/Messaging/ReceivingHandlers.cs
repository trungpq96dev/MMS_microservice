using System.Text.Json;
using MMS.Warehousing.Receiving;

namespace MMS.Warehousing;

/// <summary>Nhận đơn mua và phiếu nhập từ Procurement, trả lời yêu cầu hủy.</summary>
public sealed class ReceivingHandlers(
    IUnitOfWork uow,
    IPurchasingRepository orders,
    IInboundRequestRepository inbounds,
    IOutbox outbox,
    IAuditService audit,
    IDateTimeProvider clock,
    MessageActor actor) :
    IIntegrationEventHandler<PurchaseOrderSent>,
    IIntegrationEventHandler<InboundRequestSent>,
    IIntegrationEventHandler<ReceivingCancelRequested>
{
    public async Task HandleAsync(PurchaseOrderSent e, MessageContext context, CancellationToken ct)
    {
        await EnsureMaterialsKnownAsync(e.Lines.Select(l => l.MaterialId), e.PONumber, ct);

        var inserted = await uow.ExecuteAsync(
            """
            INSERT INTO dbo.ReceivingOrders
                (Id, PONumber, SupplierId, SupplierName, SupplierCode, SupplierEmail, WarehouseId, BinId, OrderDate, ExpectedDate,
                 Status, TotalAmount, Notes, CreatedByUserId, SubmittedAt, SentAt, CreatedAt)
            SELECT Id, PONumber, SupplierId, SupplierName, SupplierCode, SupplierEmail, WarehouseId, BinId, OrderDate, ExpectedDate,
                   N'Sent', TotalAmount, Notes, CreatedByUserId, SubmittedAt, SentAt, CreatedAt
            FROM OPENJSON(@Json) WITH
                (Id INT, PONumber NVARCHAR(32), SupplierId INT, SupplierName NVARCHAR(200), SupplierCode NVARCHAR(64),
                 SupplierEmail NVARCHAR(256), WarehouseId INT, BinId INT, OrderDate DATE, ExpectedDate DATE,
                 TotalAmount DECIMAL(18,2), Notes NVARCHAR(1000), CreatedByUserId INT,
                 SubmittedAt DATETIME2(3), SentAt DATETIME2(3), CreatedAt DATETIME2(3))
            WHERE NOT EXISTS (SELECT 1 FROM dbo.CancelledReceivings WITH (UPDLOCK, HOLDLOCK)
                              WHERE DocumentType = N'PurchaseOrder' AND DocumentId = Id);
            """, new { Json = JsonSerializer.Serialize(e) }, ct);

        if (inserted == 0)
        {
            return;
        }

        await uow.ExecuteAsync(
            """
            INSERT INTO dbo.ReceivingOrderLines
                (Id, PurchaseOrderId, LineNumber, MaterialId, OrderedQuantity, UnitPrice, LineAmount, PackingRequired, MasterMaterialSize, Note)
            SELECT Id, @OrderId, LineNumber, MaterialId, OrderedQuantity, UnitPrice, LineAmount, PackingRequired, MasterMaterialSize, Note
            FROM OPENJSON(@Json) WITH
                (Id INT, LineNumber INT, MaterialId INT, OrderedQuantity DECIMAL(18,4), UnitPrice DECIMAL(18,4),
                 LineAmount DECIMAL(18,2), PackingRequired BIT, MasterMaterialSize DECIMAL(18,4), Note NVARCHAR(500));
            """, new { OrderId = e.Id, Json = JsonSerializer.Serialize(e.Lines) }, ct);

        await InsertPackagesAsync(e.Packages, e.Id, ct);
    }

    public async Task HandleAsync(InboundRequestSent e, MessageContext context, CancellationToken ct)
    {
        await EnsureMaterialsKnownAsync(e.Lines.Select(l => l.MaterialId), e.RequestNumber, ct);

        var inserted = await uow.ExecuteAsync(
            """
            INSERT INTO dbo.InboundOrders
                (Id, RequestNumber, InboundType, RequesterUserId, DepartmentId, WarehouseId, BinId, SupplierId, PurchaseOrderId,
                 ReferencePoNumber, RequestDate, ExpectedDate, Purpose, Notes, ApprovalStatus, ReceivingStatus,
                 TotalQuantity, TotalAmount, SubmittedAt, SentAt, SentByUserId, CreatedAt)
            SELECT Id, RequestNumber, InboundType, RequesterUserId, DepartmentId, WarehouseId, BinId, SupplierId, PurchaseOrderId,
                   ReferencePoNumber, RequestDate, ExpectedDate, Purpose, Notes, N'Sent', N'NotStarted',
                   TotalQuantity, TotalAmount, SubmittedAt, SentAt, SentByUserId, CreatedAt
            FROM OPENJSON(@Json) WITH
                (Id INT, RequestNumber NVARCHAR(32), InboundType NVARCHAR(24), RequesterUserId INT, DepartmentId INT,
                 WarehouseId INT, BinId INT, SupplierId INT, PurchaseOrderId INT, ReferencePoNumber NVARCHAR(64),
                 RequestDate DATETIME2(3), ExpectedDate DATE, Purpose NVARCHAR(500), Notes NVARCHAR(1000),
                 TotalQuantity DECIMAL(18,4), TotalAmount DECIMAL(18,2), SubmittedAt DATETIME2(3), SentAt DATETIME2(3),
                 SentByUserId INT, CreatedAt DATETIME2(3))
            WHERE NOT EXISTS (SELECT 1 FROM dbo.CancelledReceivings WITH (UPDLOCK, HOLDLOCK)
                              WHERE DocumentType = N'InboundRequest' AND DocumentId = Id);
            """, new { Json = JsonSerializer.Serialize(e) }, ct);

        if (inserted == 0)
        {
            return;
        }

        await uow.ExecuteAsync(
            """
            INSERT INTO dbo.InboundOrderLines
                (Id, InboundRequestId, LineNumber, MaterialId, WarehouseId, BinId, RequestedQuantity, UnitCost, LineAmount,
                 PackingRequired, MasterMaterialSize, Note)
            SELECT Id, @RequestId, LineNumber, MaterialId, WarehouseId, BinId, RequestedQuantity, UnitCost, LineAmount,
                   PackingRequired, MasterMaterialSize, Note
            FROM OPENJSON(@Json) WITH
                (Id INT, LineNumber INT, MaterialId INT, WarehouseId INT, BinId INT, RequestedQuantity DECIMAL(18,4),
                 UnitCost DECIMAL(18,4), LineAmount DECIMAL(18,2), PackingRequired BIT, MasterMaterialSize DECIMAL(18,4),
                 Note NVARCHAR(500));
            """, new { RequestId = e.Id, Json = JsonSerializer.Serialize(e.Lines) }, ct);

        await InsertPackagesAsync(e.Packages, purchaseOrderId: null, ct);
    }

    /// <summary>
    /// Khóa chứng từ trước khi xét, nên việc chốt nhận hàng phải xếp hàng sau.
    /// PO: chưa nhận gì mới được hủy. Phiếu nhập: hủy được phần chưa về.
    /// </summary>
    public async Task HandleAsync(ReceivingCancelRequested e, MessageContext context, CancellationToken ct)
    {
        actor.Set(e.Actor);

        var rejected = e.DocumentType == ReceivingDocuments.PurchaseOrder
            ? await CancelOrderAsync(e, ct)
            : await CancelInboundAsync(e, ct);

        await outbox.EnqueueAsync(new ReceivingCancelDecided(
            e.DocumentType, e.DocumentId, rejected is null, e.Reason, rejected, e.Actor), ct);

        await audit.LogAsync(
            AuditActions.Cancel, e.DocumentType, e.DocumentId,
            newValue: new { accepted = rejected is null, e.Reason, rejected },
            description: rejected is null ? $"Cancelled receiving of {e.Number}" : $"Declined to cancel {e.Number}: {rejected}",
            cancellationToken: ct);
    }

    private async Task<string?> CancelOrderAsync(ReceivingCancelRequested e, CancellationToken ct)
    {
        var order = await orders.GetForUpdateAsync(e.DocumentId, ct);

        if (order is null)
        {
            return await RememberAsync(e, ct);
        }

        if (order.Status != PurchaseOrderStatuses.Sent || order.Details.Any(d => d.ReceivedQuantity > 0))
        {
            return "Goods have already been received for this order. Close it short instead.";
        }

        await orders.ChangeStatusAsync(
            order.Id, PurchaseOrderStatuses.Sent, PurchaseOrderStatuses.Cancelled, clock.UtcNow, e.Reason, ct);
        return null;
    }

    private async Task<string?> CancelInboundAsync(ReceivingCancelRequested e, CancellationToken ct)
    {
        await inbounds.LockAsync(e.DocumentId, ct);
        var request = await inbounds.GetByIdAsync(e.DocumentId, ct);

        if (request is null)
        {
            return await RememberAsync(e, ct);
        }

        if (request.ReceivingStatus == PurchaseOrderStatuses.Completed)
        {
            return "Receiving has already been completed for this request.";
        }

        // Giữ nguyên lô và kiện đã nhận, chỉ bỏ kiện chưa về.
        await inbounds.CancelExpectedPackagesAsync(request.RequestNumber, ct);
        await inbounds.ChangeApprovalStatusAsync(
            request.Id, request.ApprovalStatus, ApprovalStatuses.Cancelled, e.Reason, clock.UtcNow, ct);
        return null;
    }

    /// <summary>Lệnh hủy đến trước chứng từ: ghi lại để chứng từ đến sau không mở ra.</summary>
    private async Task<string?> RememberAsync(ReceivingCancelRequested e, CancellationToken ct)
    {
        await uow.ExecuteAsync(
            "INSERT INTO dbo.CancelledReceivings (DocumentType, DocumentId) VALUES (@DocumentType, @DocumentId);",
            new { e.DocumentType, e.DocumentId }, ct);
        return null;
    }

    /// <summary>
    /// Các truy vấn nhận hàng nối với bản sao vật tư. Thiếu vật tư thì dòng ấy
    /// biến mất khỏi bảng và đơn có thể bị coi là đã nhận đủ, nên chờ cho có đã:
    /// ném lỗi để message được giao lại.
    /// </summary>
    private async Task EnsureMaterialsKnownAsync(IEnumerable<int> materialIds, string number, CancellationToken ct)
    {
        var ids   = materialIds.Distinct().ToList();
        var known = await uow.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.MaterialReplicas m JOIN dbo.UnitReplicas u ON u.Id = m.UomId WHERE m.Id IN @ids;", new { ids }, ct);

        if (known != ids.Count)
        {
            throw new InvalidOperationException($"{number}: chưa nhận đủ dữ liệu vật tư từ MasterData.");
        }
    }

    private async Task InsertPackagesAsync(IReadOnlyList<ExpectedPackage> packages, int? purchaseOrderId, CancellationToken ct) =>
        await uow.ExecuteAsync(
            """
            INSERT INTO dbo.Packages (PackageNumber, MaterialId, WarehouseId, BinId, Quantity, Status, PurchaseOrderId, CreatedAt)
            SELECT PackageNumber, MaterialId, WarehouseId, BinId, Quantity, N'Expected', @purchaseOrderId, SYSUTCDATETIME()
            FROM OPENJSON(@Json) WITH
                (PackageNumber NVARCHAR(64), MaterialId INT, WarehouseId INT, BinId INT, Quantity DECIMAL(18,4));
            """, new { purchaseOrderId, Json = JsonSerializer.Serialize(packages) }, ct);
}
