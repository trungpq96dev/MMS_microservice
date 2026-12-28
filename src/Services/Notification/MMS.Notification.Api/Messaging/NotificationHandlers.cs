namespace MMS.Notification.Messaging;

/// <summary>Event nghiệp vụ → dòng email chờ gửi. Việc gửi do EmailQueueWorker làm, tách khỏi transaction này.</summary>
public sealed class NotificationHandlers(EmailNotificationService emails, DirectoryRepository directory, MessageActor actor) :
    IIntegrationEventHandler<IssueRequestNotice>,
    IIntegrationEventHandler<PurchaseOrderSent>,
    IIntegrationEventHandler<SupplierEmailRequested>,
    IIntegrationEventHandler<InboundRequestSent>,
    IIntegrationEventHandler<LowStockDetected>,
    IIntegrationEventHandler<BudgetTopUpRequested>
{
    public async Task HandleAsync(IssueRequestNotice e, MessageContext context, CancellationToken ct)
    {
        actor.Set(e.Actor);

        var materials = await directory.GetMaterialsAsync(e.Lines.Select(l => l.MaterialId), ct);
        var warehouse = await directory.GetWarehouseAsync(e.WarehouseId, ct);

        await emails.EnqueueIssueRequestEventAsync(new IssueRequestInfo
        {
            Notice            = e,
            RequesterFullName = (await directory.GetRecipientAsync(e.RequesterUserId, ct))?.FullName,
            DepartmentName    = await directory.GetDepartmentNameAsync(e.DepartmentId, ct),
            WarehouseCode     = warehouse.Code,
            WarehouseName     = warehouse.Name,
            Lines = [.. e.Lines.Select(l => new IssueRequestInfoLine(
                materials[l.MaterialId].MaterialCode, materials[l.MaterialId].MaterialName, materials[l.MaterialId].UomCode,
                l.RequestedQuantity, l.UnitPrice, l.TotalAmount))]
        }, ct);
    }

    public async Task HandleAsync(PurchaseOrderSent e, MessageContext context, CancellationToken ct)
    {
        actor.Set(new EventActor(e.CreatedByUserId, null));
        await emails.EnqueuePurchaseOrderSentAsync(await ToDocumentAsync(e, ct), isResend: false, ct);
    }

    public async Task HandleAsync(SupplierEmailRequested e, MessageContext context, CancellationToken ct)
    {
        actor.Set(e.Actor);
        await emails.EnqueuePurchaseOrderSentAsync(await ToDocumentAsync(e.Order, ct), isResend: true, ct);
    }

    public async Task HandleAsync(InboundRequestSent e, MessageContext context, CancellationToken ct)
    {
        actor.Set(new EventActor(e.SentByUserId, null));

        var materials = await directory.GetMaterialsAsync(e.Lines.Select(l => l.MaterialId), ct);
        var warehouse = await directory.GetWarehouseAsync(e.WarehouseId, ct);
        var supplier  = await directory.GetSupplierAsync(e.SupplierId, ct);
        var lines     = new List<SupplierDocumentLine>();

        foreach (var l in e.Lines)
        {
            var m = materials[l.MaterialId];
            lines.Add(new SupplierDocumentLine(
                l.LineNumber, l.MaterialId, m.MaterialCode, m.MaterialName, m.UomCode,
                (await directory.GetWarehouseAsync(l.WarehouseId, ct)).Code, await directory.GetBinCodeAsync(l.BinId, ct),
                l.RequestedQuantity, l.UnitCost, l.LineAmount, l.PackingRequired, l.MasterMaterialSize));
        }

        await emails.EnqueueInboundRequestSentAsync(new SupplierDocument(
            "Inbound Request", e.Id, e.RequestNumber, supplier?.Name, supplier?.Code, supplier?.Email, e.ReferencePoNumber,
            warehouse.Code, warehouse.Name, await directory.GetBinCodeAsync(e.BinId, ct),
            DateOnly.FromDateTime(e.CreatedAt), e.ExpectedDate,
            (await directory.GetRecipientAsync(e.RequesterUserId, ct))?.FullName, e.CreatedAt, e.SentAt, e.Notes, e.TotalAmount,
            lines, [.. e.Packages.Select(p => ToPackage(p, lines.First(l => l.MaterialId == p.MaterialId)))]), ct);
    }

    public async Task HandleAsync(LowStockDetected e, MessageContext context, CancellationToken ct) =>
        await emails.EnqueueLowStockAlertAsync(
            e, (await directory.GetMaterialsAsync([e.MaterialId], ct))[e.MaterialId],
            await directory.GetWarehouseAsync(e.WarehouseId, ct), ct);

    public Task HandleAsync(BudgetTopUpRequested e, MessageContext context, CancellationToken ct) =>
        emails.EnqueueBudgetTopUpAsync(e, ct);

    private async Task<SupplierDocument> ToDocumentAsync(PurchaseOrderSent e, CancellationToken ct)
    {
        var materials = await directory.GetMaterialsAsync(e.Lines.Select(l => l.MaterialId), ct);
        var warehouse = await directory.GetWarehouseAsync(e.WarehouseId, ct);
        var bin       = await directory.GetBinCodeAsync(e.BinId, ct);
        var lines     = e.Lines.Select(l => new SupplierDocumentLine(
            l.LineNumber, l.MaterialId, materials[l.MaterialId].MaterialCode, materials[l.MaterialId].MaterialName,
            materials[l.MaterialId].UomCode, warehouse.Code, bin, l.OrderedQuantity, l.UnitPrice, l.LineAmount,
            l.PackingRequired, l.MasterMaterialSize)).ToList();

        return new SupplierDocument(
            "Purchase Order", e.Id, e.PONumber, e.SupplierName, e.SupplierCode, e.SupplierEmail, null,
            warehouse.Code, warehouse.Name, bin, e.OrderDate, e.ExpectedDate,
            await directory.GetUserNameAsync(e.CreatedByUserId, ct), e.CreatedAt, e.SentAt, e.Notes, e.TotalAmount,
            lines, [.. e.Packages.Select(p => ToPackage(p, lines.First(l => l.MaterialId == p.MaterialId)))]);
    }

    private static SupplierDocumentPackage ToPackage(ExpectedPackage p, SupplierDocumentLine line) =>
        new(p.PackageNumber, p.MaterialId, p.Quantity, line.WarehouseCode, line.BinCode);
}
