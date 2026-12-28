namespace MMS.Procurement.Features.PurchaseOrders;

/// <summary>
/// Vòng đời đơn mua hàng (spec 9.1, 9.2).
///
/// Draft → Submitted → Sent → PartiallyReceived → Completed.
///
/// Mốc <c>Sent</c> là lúc QR kiện được sinh và in ra đưa cho nhà cung cấp. Từ
/// đó dòng hàng của đơn không sửa được nữa: sửa số lượng sau khi QR đã rời khỏi
/// hệ thống nghĩa là mã dán trên thùng hàng không còn khớp với dữ liệu.
/// </summary>
public sealed class PurchaseOrderService
{
    private readonly IPurchaseOrderRepository    _orders;
    private readonly IMaterialRepository      _materials;
    private readonly IWarehouseRepository     _warehouses;
    private readonly ISupplierRepository _catalog;
    private readonly IOutbox _outbox;
    private readonly IUnitOfWork              _uow;
    private readonly ICurrentUser             _currentUser;
    private readonly IAuditService            _audit;
    private readonly IDateTimeProvider        _clock;
    private readonly IMonthlyPlanRepository _plans;

    public PurchaseOrderService(
        IPurchaseOrderRepository orders,
        IMaterialRepository materials,
        IWarehouseRepository warehouses,
        ISupplierRepository catalog,
        IOutbox outbox,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock,
        IMonthlyPlanRepository plans)
    {
        _plans       = plans;
        _orders      = orders;
        _materials   = materials;
        _warehouses  = warehouses;
        _catalog     = catalog;
        _outbox      = outbox;
        _uow         = uow;
        _currentUser = currentUser;
        _audit       = audit;
        _clock       = clock;
    }

    // ------------------------------------------------------------------ đọc --

    public async Task<PagedResult<PurchaseOrderListItemDto>> SearchAsync(
        PagedQuery query, PurchaseOrderFilter filter, CancellationToken ct = default)
    {
        var result = await _orders.SearchAsync(query, filter, ct);

        return result.Map(po => new PurchaseOrderListItemDto(
            po.Id, po.PONumber, po.SupplierName, po.WarehouseCode ?? string.Empty,
            po.OrderDate, po.ExpectedDate, po.Status, PurchaseOrderStatuses.Label(po.Status),
            po.TotalAmount, ReceivedPercent(po), po.Details.Count,
            po.CreatedByUserId, po.CreatedByFullName ?? string.Empty));
    }

    public async Task<PurchaseOrderDto> GetAsync(int id, CancellationToken ct = default)
    {
        var order = await _orders.GetByIdAsync(id, ct)
                    ?? throw new NotFoundException("Purchase order not found.");

        return ToDto(order);
    }

    public async Task<PurchaseOrderDto> GetByNumberAsync(string poNumber, CancellationToken ct = default)
    {
        var order = await _orders.GetByNumberAsync(poNumber.Trim(), ct)
                    ?? throw new NotFoundException($"Purchase order {poNumber} not found.");

        return ToDto(order);
    }

    // ------------------------------------------------------------- thay đổi --

    public Task<PurchaseOrderDto> CreateAsync(
        SavePurchaseOrderRequest input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var now   = _clock.UtcNow;
            var lines = await ValidateLinesAsync(input, innerCt);

            await EnsureWarehouseAsync(input.WarehouseId, input.BinId, innerCt);
            var (supplierId, supplierCode, supplierName, supplierEmail) =
                await ResolveSupplierAsync(input, innerCt);

            var order = new PurchaseOrder
            {
                PONumber        = await _orders.NextPoNumberAsync(now, innerCt),
                SupplierId      = supplierId,
                SupplierName    = supplierName,
                SupplierCode    = supplierCode,
                SupplierEmail   = supplierEmail,
                WarehouseId     = input.WarehouseId,
                BinId           = input.BinId,
                OrderDate       = input.OrderDate,
                ExpectedDate    = input.ExpectedDate,
                Status          = PurchaseOrderStatuses.Draft,
                TotalAmount     = lines.Sum(l => l.LineAmount),
                Notes           = input.Notes?.Trim(),
                CreatedByUserId = _currentUser.UserId!.Value,
            };

            order.Id = await _orders.InsertAsync(order, innerCt);

            await SaveLinesAsync(order.Id, lines, innerCt);

            await _audit.LogAsync(
                AuditActions.Create, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { order.PONumber, order.SupplierName, order.TotalAmount, lineCount = lines.Count },
                description: $"Created purchase order {order.PONumber} for {order.SupplierName}",
                cancellationToken: innerCt);

            var saved = await _orders.GetByIdAsync(order.Id, innerCt);

            return ToDto(saved!);
        }, cancellationToken: ct);

    public Task<PurchaseOrderDto> UpdateAsync(
        int id, SavePurchaseOrderRequest input, byte[] rowVersion, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var order = await _orders.GetForUpdateAsync(id, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            EnsureEditable(order);

            var lines = await ValidateLinesAsync(input, innerCt);

            await EnsureWarehouseAsync(input.WarehouseId, input.BinId, innerCt);
            var (supplierId, supplierCode, supplierName, supplierEmail) =
                await ResolveSupplierAsync(input, innerCt);

            order.SupplierId    = supplierId;
            order.SupplierName  = supplierName;
            order.SupplierCode  = supplierCode;
            order.SupplierEmail = supplierEmail;
            order.WarehouseId   = input.WarehouseId;
            order.BinId        = input.BinId;
            order.OrderDate    = input.OrderDate;
            order.ExpectedDate = input.ExpectedDate;
            order.Notes        = input.Notes?.Trim();
            order.TotalAmount  = lines.Sum(l => l.LineAmount);

            var affected = await _orders.UpdateAsync(order, rowVersion, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict,
                    "This purchase order was updated by another user. Please refresh and try again.");
            }

            // Liên kết với kế hoạch tháng bị ON DELETE CASCADE cuốn theo dòng
            // PO cũ, nên phải đọc ra và trả phần đã đặt TRƯỚC khi xóa — rồi
            // dựng lại theo vật tư. Thiếu bước này, sửa một dòng PO là kế
            // hoạch mất chỗ đã đặt mà không ai hay (E34).
            var planLinks = await _plans.GetOrderLinksForOrderAsync(order.Id, innerCt);
            await _plans.ReleaseOrderLinksForOrderAsync(order.Id, innerCt);

            // Xóa rồi ghi lại toàn bộ dòng hàng: đơn chưa gửi nhà cung cấp nên
            // chưa có kiện nào trỏ vào dòng cũ, và cách này giữ LineNumber liền
            // mạch thay vì phải lần ra dòng nào thêm, sửa hay bớt.
            await _orders.DeleteDetailsAsync(order.Id, innerCt);
            await SaveLinesAsync(order.Id, lines, innerCt);

            await RelinkPlanAsync(order.Id, planLinks, innerCt);

            await _audit.LogAsync(
                AuditActions.Update, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { order.SupplierName, order.TotalAmount, lineCount = lines.Count },
                description: $"Updated purchase order {order.PONumber}",
                cancellationToken: innerCt);

            var saved = await _orders.GetByIdAsync(order.Id, innerCt);

            return ToDto(saved!);
        }, cancellationToken: ct);

    /// <summary>
    /// Dựng lại liên kết với kế hoạch tháng sau khi dòng PO đã được ghi lại.
    ///
    /// Khớp theo vật tư: dòng cũ và dòng mới có Id khác nhau, nhưng cùng vật
    /// tư thì vẫn là cùng một phần của kế hoạch. Vật tư bị bỏ khỏi đơn thì
    /// phần đã đặt của nó đã được trả lại ở bước trước và không gắn lại nữa.
    /// </summary>
    private async Task RelinkPlanAsync(
        int orderId, IReadOnlyList<PlanOrderLink> links, CancellationToken ct)
    {
        if (links.Count == 0)
        {
            return;
        }

        var saved = await _orders.GetByIdAsync(orderId, ct);

        if (saved is null)
        {
            return;
        }

        var lineByMaterial = saved.Details
            .GroupBy(d => d.MaterialId)
            .ToDictionary(g => g.Key, g => g.First());

        foreach (var link in links)
        {
            if (!lineByMaterial.TryGetValue(link.MaterialId, out var line))
            {
                continue;
            }

            // Không gắn lại nhiều hơn số đang đặt trên dòng mới.
            var quantity = Math.Min(link.Quantity, line.OrderedQuantity);

            if (quantity <= 0)
            {
                continue;
            }

            var linked = await _plans.AddOrderLinkAsync(link.PlanItemId, line.Id, quantity, ct);

            if (linked == 0)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict,
                    "The monthly plan line backing this order changed while it was being edited. "
                    + "Please reload the order and try again.");
            }
        }
    }

    public Task<PurchaseOrderDto> SubmitAsync(int id, CancellationToken ct = default) =>
        TransitionAsync(
            id, PurchaseOrderStatuses.Draft, PurchaseOrderStatuses.Submitted,
            AuditActions.Submit, "Submitted purchase order", ct);

    /// <summary>
    /// Gửi đơn cho nhà cung cấp và sinh QR kiện (spec 9.1).
    ///
    /// Hai việc này đi liền nhau trong một transaction vì chúng là một quyết
    /// định: từ lúc QR in ra, kiện tồn tại trên giấy và đơn không sửa được nữa.
    /// </summary>
    public Task<PurchaseOrderDto> SendAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var order = await _orders.GetForUpdateAsync(id, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            if (order.Status != PurchaseOrderStatuses.Submitted)
            {
                throw new BusinessRuleException(
                        ErrorCodes.InvalidStatusTransition,
                        $"Order is in '{PurchaseOrderStatuses.Label(order.Status)}' status; "
                        + "only submitted orders can be sent to the supplier.")
                    .With("status", order.Status);
            }

            if (order.Details.Count == 0)
            {
                throw new BusinessRuleException(
                    ProcurementErrors.PoNoLines, "Purchase order has no line items.");
            }

            var now      = _clock.UtcNow;
            var affected = await _orders.ChangeStatusAsync(
                order.Id, PurchaseOrderStatuses.Submitted, PurchaseOrderStatuses.Sent, now, null, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.InvalidStatusTransition, "This purchase order was just processed by another user.");
            }

            var generatedPackages = await GeneratePackagesAsync(order, innerCt);

            await _audit.LogAsync(
                AuditActions.PoSend, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { order.PONumber, packageCount = generatedPackages.Count, order.SupplierEmail },
                description: $"Sent PO {order.PONumber} to {order.SupplierName}, generated {generatedPackages.Count} QR package(s)",
                cancellationToken: innerCt);

            var saved = await _orders.GetByIdAsync(order.Id, innerCt);

            await _outbox.EnqueueAsync(ToSentEvent(saved!, now, generatedPackages), innerCt);

            return ToDto(saved!);
        }, cancellationToken: ct);

    public Task<PurchaseOrderDto> CancelAsync(
        int id, string reason, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var order = await _orders.GetForUpdateAsync(id, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            if (!PurchaseOrderStatuses.IsCancellable(order.Status))
            {
                throw new BusinessRuleException(
                        ProcurementErrors.PoNotCancellable,
                        $"Order is in '{PurchaseOrderStatuses.Label(order.Status)}' status and cannot be cancelled.")
                    .With("status", order.Status);
            }

            // Hàng đã về một phần thì không hủy: tồn kho đã ghi, và xóa đơn đi
            // sẽ để lại lô hàng không có chứng từ nguồn.
            if (order.Details.Any(d => d.ReceivedQuantity > 0))
            {
                throw new BusinessRuleException(
                    ProcurementErrors.PoNotCancellable,
                    "This order has already been partially received and cannot be cancelled. Please close it after receiving completes.");
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Cancellation reason is required.");
            }

            // Đã gửi NCC thì hàng có thể đang ở cửa kho: để Warehouse quyết định.
            // Phần đã đặt của kế hoạch tháng chỉ trả lại khi kho đồng ý.
            if (order.Status == PurchaseOrderStatuses.Sent)
            {
                return await RequestCancellationAsync(order, reason.Trim(), innerCt);
            }

            var affected = await _orders.ChangeStatusAsync(
                order.Id, order.Status, PurchaseOrderStatuses.Cancelled,
                _clock.UtcNow, reason.Trim(), innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.InvalidStatusTransition, "This purchase order was just processed by another user.");
            }

            // Trả phần đã đặt về cho kế hoạch tháng, trong cùng giao dịch.
            // Không trả thì kế hoạch 80 + PO 80 + hủy = vẫn "đã đặt 80", và
            // không ai lập lại PO cho dòng ấy được nữa (E34).
            await _plans.ReleaseOrderLinksForOrderAsync(order.Id, innerCt);

            await _audit.LogAsync(
                AuditActions.Cancel, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { order.PONumber, reason },
                description: $"Cancelled PO {order.PONumber}: {reason.Trim()}",
                cancellationToken: innerCt);

            var saved = await _orders.GetByIdAsync(order.Id, innerCt);

            return ToDto(saved!);
        }, cancellationToken: ct);

    // ---------------------------------------------------------- hỗ trợ --

    private async Task<PurchaseOrderDto> RequestCancellationAsync(
        PurchaseOrder order, string reason, CancellationToken ct)
    {
        var affected = await _orders.ChangeStatusAsync(
            order.Id, PurchaseOrderStatuses.Sent, PurchaseOrderStatuses.CancelRequested, _clock.UtcNow, reason, ct);

        if (affected == 0)
        {
            throw new ConflictException(
                ErrorCodes.InvalidStatusTransition, "This purchase order was just processed by another user.");
        }

        await _outbox.EnqueueAsync(new ReceivingCancelRequested(
            ReceivingDocuments.PurchaseOrder, order.Id, order.PONumber, reason,
            new EventActor(_currentUser.UserId, _currentUser.UserName)), ct);

        await _audit.LogAsync(
            AuditActions.Cancel, AuditEntityTypes.PurchaseOrder, order.Id,
            newValue: new { order.PONumber, reason, status = PurchaseOrderStatuses.CancelRequested },
            description: $"Requested cancellation of PO {order.PONumber}; waiting for warehouse",
            cancellationToken: ct);

        return ToDto((await _orders.GetByIdAsync(order.Id, ct))!);
    }

    private Task<PurchaseOrderDto> TransitionAsync(
        int id, string from, string to, string action, string description, CancellationToken ct) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var order = await _orders.GetForUpdateAsync(id, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            if (order.Status != from)
            {
                throw new BusinessRuleException(
                        ErrorCodes.InvalidStatusTransition,
                        $"Order is in '{PurchaseOrderStatuses.Label(order.Status)}' status "
                        + $"and cannot transition to '{PurchaseOrderStatuses.Label(to)}'.")
                    .With("status", order.Status);
            }

            if (order.Details.Count == 0)
            {
                throw new BusinessRuleException(
                    ProcurementErrors.PoNoLines, "Purchase order has no line items.");
            }

            var affected = await _orders.ChangeStatusAsync(
                order.Id, from, to, _clock.UtcNow, null, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.InvalidStatusTransition, "This purchase order was just processed by another user.");
            }

            await _audit.LogAsync(
                action, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { order.PONumber, from, to },
                description: $"{description} {order.PONumber}",
                cancellationToken: innerCt);

            var saved = await _orders.GetByIdAsync(order.Id, innerCt);

            return ToDto(saved!);
        }, cancellationToken: ct);

    public Task ResendEmailAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var order = await _orders.GetByIdAsync(id, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            if (order.Status is not (PurchaseOrderStatuses.Sent or PurchaseOrderStatuses.PartiallyReceived
                or PurchaseOrderStatuses.Completed))
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    "Emails can only be resent for purchase orders already sent to the supplier.");
            }

            await _outbox.EnqueueAsync(new SupplierEmailRequested(
                ToSentEvent(order, order.SentAt ?? _clock.UtcNow, PlanPackages(order)),
                new EventActor(_currentUser.UserId, _currentUser.UserName)), innerCt);
            return true;
        }, cancellationToken: ct);

    private static PurchaseOrderSent ToSentEvent(
        PurchaseOrder order, DateTime sentAt, IReadOnlyList<ExpectedPackage> packages) => new(
        order.Id, order.PONumber, order.SupplierId, order.SupplierName, order.SupplierCode, order.SupplierEmail,
        order.WarehouseId, order.BinId, order.OrderDate, order.ExpectedDate, order.TotalAmount, order.Notes,
        order.CreatedByUserId, order.SubmittedAt, sentAt, order.CreatedAt,
        [.. order.Details.Select(d => new PurchaseOrderLineSent(
            d.Id, d.LineNumber, d.MaterialId, d.OrderedQuantity, d.UnitPrice, d.LineAmount,
            d.PackingRequired, d.MasterMaterialSize, d.Note))],
        packages);

    /// <summary>Mã kiện suy ra được từ dòng đơn, nên gửi lại thư vẫn đúng tem đã in.</summary>
    private static List<ExpectedPackage> PlanPackages(PurchaseOrder order)
    {
        var packages = new List<ExpectedPackage>();

        foreach (var detail in order.Details.Where(d => d.PackingRequired).OrderBy(d => d.LineNumber))
        {
            foreach (var quantity in SplitIntoPackages(detail.OrderedQuantity, detail.MasterMaterialSize))
            {
                packages.Add(new ExpectedPackage(
                    $"{order.PONumber}-{packages.Count + 1:D2}", detail.MaterialId, order.WarehouseId, order.BinId, quantity));
            }
        }

        return packages;
    }

    /// <summary>
    /// Chốt mã kiện để in tem gửi NCC. Kiện thật do Warehouse tạo từ event;
    /// ở đây chỉ giữ số lượng kiện mỗi dòng.
    /// </summary>
    private async Task<List<ExpectedPackage>> GeneratePackagesAsync(PurchaseOrder order, CancellationToken ct)
    {
        var packages = PlanPackages(order);

        foreach (var detail in order.Details.Where(d => d.PackingRequired))
        {
            await _orders.SetPackageCountAsync(detail.Id, packages.Count(p => p.MaterialId == detail.MaterialId), ct);
        }

        return packages;
    }

    private async Task<(int? SupplierId, string? SupplierCode, string SupplierName, string? SupplierEmail)>
        ResolveSupplierAsync(SavePurchaseOrderRequest input, CancellationToken ct)
    {
        if (input.SupplierId is int supplierId)
        {
            var supplier = await _catalog.GetSupplierByIdAsync(supplierId, ct)
                           ?? throw new NotFoundException(AuditEntityTypes.Supplier, supplierId);

            if (!supplier.IsActive)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, $"Supplier {supplier.Code} is inactive.");
            }

            var email = string.IsNullOrWhiteSpace(input.SupplierEmail)
                ? supplier.Email
                : input.SupplierEmail.Trim();

            return (supplier.Id, supplier.Code, supplier.Name, email);
        }

        if (string.IsNullOrWhiteSpace(input.SupplierName))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, "Please select or enter a supplier name.");
        }

        return (
            null,
            string.IsNullOrWhiteSpace(input.SupplierCode) ? null : input.SupplierCode.Trim(),
            input.SupplierName.Trim(),
            string.IsNullOrWhiteSpace(input.SupplierEmail) ? null : input.SupplierEmail.Trim());
    }

    /// <summary>Chia số đặt thành các kiện đầy, rồi một kiện cho phần dư.</summary>
    internal static IEnumerable<decimal> SplitIntoPackages(decimal ordered, decimal packSize)
    {
        if (packSize <= 0)
        {
            yield return ordered;
            yield break;
        }

        var full = Math.Floor(ordered / packSize);

        for (var i = 0; i < full; i++)
        {
            yield return packSize;
        }

        var remainder = ordered - (full * packSize);

        if (remainder > 0)
        {
            yield return remainder;
        }
    }

    private async Task<List<PurchaseOrderDetail>> ValidateLinesAsync(
        SavePurchaseOrderRequest input, CancellationToken ct)
    {
        if (input.Lines.Count == 0)
        {
            throw new BusinessRuleException(
                ProcurementErrors.PoNoLines, "Purchase order must have at least one line item.");
        }

        var duplicate = input.Lines
            .GroupBy(l => l.MaterialId)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicate is not null)
        {
            throw new BusinessRuleException(
                    ProcurementErrors.PoDuplicateMaterial,
                    "Each material can appear only once in a purchase order; please combine quantities on a single line.")
                .With("materialId", duplicate.Key);
        }

        var lines      = new List<PurchaseOrderDetail>();
        var lineNumber = 0;

        foreach (var line in input.Lines)
        {
            if (line.OrderedQuantity <= 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Ordered quantity must be greater than 0.");
            }

            if (line.UnitPrice < 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Unit price cannot be negative.");
            }

            var material = await _materials.GetByIdAsync(line.MaterialId, ct)
                           ?? throw new NotFoundException($"Material #{line.MaterialId} was not found.");

            if (!material.IsActive)
            {
                throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        $"Material {material.MaterialCode} is inactive.")
                    .With("materialCode", material.MaterialCode);
            }

            lineNumber++;

            lines.Add(new PurchaseOrderDetail
            {
                LineNumber      = lineNumber,
                MaterialId      = material.Id,
                OrderedQuantity = line.OrderedQuantity,
                UnitPrice       = line.UnitPrice,
                LineAmount      = line.OrderedQuantity * line.UnitPrice,
                // Chốt cấu hình vật tư vào đơn: đổi cấu hình sau không được phép
                // đổi số kiện của một đơn đã sinh QR.
                PackingRequired    = material.PackingRequired,
                MasterMaterialSize = material.PackingRequired ? material.MasterMaterialSize : 1,
                Note               = line.Note?.Trim(),
            });
        }

        return lines;
    }

    private async Task SaveLinesAsync(
        int purchaseOrderId, IEnumerable<PurchaseOrderDetail> lines, CancellationToken ct)
    {
        foreach (var line in lines)
        {
            line.PurchaseOrderId = purchaseOrderId;
            line.Id = await _orders.InsertDetailAsync(line, ct);
        }
    }

    private async Task EnsureWarehouseAsync(int warehouseId, int? binId, CancellationToken ct)
    {
        var warehouse = await _warehouses.GetByIdAsync(warehouseId, ct)
                        ?? throw new NotFoundException($"Warehouse #{warehouseId} was not found.");

        if (!warehouse.IsActive)
        {
            throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, $"Warehouse {warehouse.Code} is inactive.")
                .With("warehouseCode", warehouse.Code);
        }

        if (binId is null)
        {
            return;
        }

        var bins = await _warehouses.GetBinsAsync(warehouseId, ct);

        if (bins.All(b => b.Id != binId))
        {
            throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Selected bin does not belong to the chosen warehouse.")
                .With("binId", binId);
        }
    }

    private static void EnsureEditable(PurchaseOrder order)
    {
        if (!PurchaseOrderStatuses.IsEditable(order.Status))
        {
            throw new BusinessRuleException(
                    ProcurementErrors.PoNotEditable,
                    $"Order is in '{PurchaseOrderStatuses.Label(order.Status)}' status. "
                    + "Once sent to the supplier, package QR labels have been printed and line items cannot be modified.")
                .With("status", order.Status);
        }
    }

    private static decimal ReceivedPercent(PurchaseOrder order)
    {
        var ordered = order.Details.Sum(d => d.OrderedQuantity);

        return ordered <= 0
            ? 0
            : Math.Round(order.Details.Sum(d => d.ReceivedQuantity) / ordered * 100, 1);
    }

    private static PurchaseOrderDto ToDto(PurchaseOrder order)
    {
        var lines = order.Details
            .OrderBy(d => d.LineNumber)
            .Select(d => new PurchaseOrderLineDto(
                d.Id, d.LineNumber, d.MaterialId,
                d.MaterialCode ?? string.Empty, d.MaterialName ?? string.Empty, d.UomCode ?? string.Empty,
                d.OrderedQuantity, d.ReceivedQuantity, d.RemainingQuantity,
                d.UnitPrice, d.LineAmount, d.PackingRequired, d.MasterMaterialSize,
                d.PackageCount, d.Note))
            .ToList();

        return new PurchaseOrderDto(
            order.Id, order.PONumber, order.SupplierId, order.SupplierName, order.SupplierCode, order.SupplierEmail,
            order.WarehouseId, order.WarehouseCode ?? string.Empty, order.WarehouseName ?? string.Empty,
            order.BinId, order.BinCode,
            order.OrderDate, order.ExpectedDate,
            order.Status, PurchaseOrderStatuses.Label(order.Status),
            order.TotalAmount, ReceivedPercent(order),
            order.Notes, order.CancelReason,
            order.CreatedByUserName ?? string.Empty, order.CreatedByFullName ?? string.Empty,
            order.SubmittedAt, order.SentAt, order.CompletedAt, order.CreatedAt,
            Convert.ToBase64String(order.RowVersion),
            lines,
            order.CancelRejectedBecause);
    }

}
