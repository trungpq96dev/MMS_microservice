using Microsoft.Extensions.Logging;

namespace MMS.Warehouse.Features.Receiving;

/// <summary>
/// Nhận hàng theo đơn mua (spec 9.3).
///
/// Luồng chia làm hai nhịp, và sự tách đôi này là cố ý:
///
///   quét  — ghi lại từng kiện hoặc từng lượng lẻ người ở kho đếm được;
///   chốt  — xác nhận, và chỉ lúc đó tồn kho, lô và sổ cái mới được ghi.
///
/// Spec 9.3 nói thẳng "xác nhận nhận hàng mới ghi nhận tồn kho". Quét xong mà
/// tồn đã nhảy thì một lần quét nhầm đã là một bút toán kho, và đường lùi duy
/// nhất là bút toán điều chỉnh.
/// </summary>
public sealed class ReceivingService
{
    private readonly IReceivingOrderRepository      _orders;
    private readonly IPackageRepository         _packages;
    private readonly IShortageReasonRepository    _catalog;
    private readonly InventoryService           _inventory;
    private readonly IOutbox             _outbox;
    private readonly IUnitOfWork                _uow;
    private readonly ICurrentUser               _currentUser;
    private readonly IAuditService              _audit;
    private readonly IDateTimeProvider          _clock;
    private readonly ILogger<ReceivingService>  _logger;

    public ReceivingService(
        IReceivingOrderRepository orders,
        IPackageRepository packages,
        IShortageReasonRepository catalog,
        InventoryService inventory,
        IOutbox outbox,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock,
        ILogger<ReceivingService> logger)
    {
        _orders      = orders;
        _packages    = packages;
        _catalog     = catalog;
        _inventory   = inventory;
        _outbox      = outbox;
        _uow         = uow;
        _currentUser = currentUser;
        _audit       = audit;
        _clock       = clock;
        _logger      = logger;
    }

    // ------------------------------------------------------------------ đọc --

    public async Task<ReceivingBoardDto> GetBoardAsync(int purchaseOrderId, CancellationToken ct = default)
    {
        var order = await _orders.GetByIdAsync(purchaseOrderId, ct)
                    ?? throw new NotFoundException("Purchase order not found.");

        return await BuildBoardAsync(order, ct);
    }

    /// <summary>Quét PO QR trên tablet để mở màn hình nhận hàng (spec 9.1).</summary>
    public async Task<ReceivingBoardDto> ResolveByNumberAsync(string poNumber, CancellationToken ct = default)
    {
        var order = await _orders.GetByNumberAsync(poNumber.Trim(), ct)
                    ?? throw new NotFoundException($"Purchase order {poNumber} not found.");

        return await BuildBoardAsync(order, ct);
    }

    public Task<IReadOnlyList<PendingReceivingOrderDto>> GetPendingOrdersAsync(
        int? warehouseId, CancellationToken ct = default) =>
        _orders.GetPendingReceivingOrdersAsync(warehouseId, ct);

    public Task<GoodsReceiptSearchResultDto> SearchReceiptsAsync(
        PagedQuery query, GoodsReceiptFilter filter, CancellationToken ct = default) =>
        _orders.SearchReceiptsAsync(query, filter, ct);

    public async Task<GoodsReceiptDetailDto> GetReceiptDetailAsync(int id, CancellationToken ct = default) =>
        await _orders.GetReceiptDetailAsync(id, ct)
        ?? throw new NotFoundException("Goods receipt not found.");

    // ------------------------------------------------------------- thay đổi --

    /// <summary>
    /// Quét một kiện đã sinh QR từ lúc gửi đơn.
    ///
    /// Kiện mang sẵn vật tư, số lượng, kho và bin, nên người ở kho không phải gõ
    /// gì: QR chỉ chứa mã kiện, backend tra phần còn lại (spec 6.1).
    /// </summary>
    public Task<ReceivingBoardDto> ScanPackageAsync(
        int purchaseOrderId, ScanReceivingPackageRequest input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            // GetForUpdate chứ không GetById: luồng chốt phiếu khóa đơn rồi đọc
            // lần quét đang chờ. Luồng ghi mà không khóa thì chen được vào
            // giữa lúc chốt đọc và lúc chốt đóng dấu (B9).
            var order = await _orders.GetForUpdateAsync(purchaseOrderId, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            // Gửi lại cùng ScanId là retry do mạng chập chờn hoặc quét đúp
            // realtime, không phải thao tác mới: trả về đúng màn hình hiện tại (QĐ-04).
            var replay = await _orders.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await BuildBoardAsync(order, innerCt);
            }

            EnsureReceivable(order);

            var package = await _packages.GetByNumberForUpdateAsync(input.PackageNumber.Trim(), innerCt)
                          ?? throw new NotFoundException($"Package {input.PackageNumber} not found.");

            if (package.PurchaseOrderId != order.Id)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.PackageWrongPo,
                        package.PurchaseOrderId is null
                            ? $"Package {package.PackageNumber} does not belong to any purchase order."
                            : $"Package {package.PackageNumber} belongs to another purchase order.")
                    .With("packageNumber", package.PackageNumber);
            }

            if (package.Status != PackageStatuses.Expected)
            {
                // Kiện đã nhận rồi, hoặc đã xuất, hoặc bị đánh hỏng. Dù lý do
                // nào thì nó cũng không phải hàng đang về.
                throw new ConflictException(
                        WarehouseErrors.PackageNotExpected,
                        $"Package {package.PackageNumber} is currently in "
                        + $"'{PackageStatuses.Label(package.Status)}' status and cannot be received again.")
                    .With("packageNumber", package.PackageNumber)
                    .With("packageStatus", package.Status);
            }

            var existing = await _orders.GetActiveScanForPackageAsync(package.Id, innerCt);

            if (existing is not null)
            {
                throw new ConflictException(
                        WarehouseErrors.PackageAlreadyReceived,
                        $"Package {package.PackageNumber} has already been scanned.")
                    .With("packageNumber", package.PackageNumber);
            }

            var detail = order.Details.FirstOrDefault(d => d.MaterialId == package.MaterialId)
                         ?? throw new BusinessRuleException(
                                 WarehouseErrors.MaterialNotInRequest,
                                 $"Material {package.MaterialCode} is not in purchase order {order.PONumber}.")
                             .With("materialCode", package.MaterialCode);

            await EnsureWithinOrderedAsync(order, detail, package.Quantity, innerCt);

            var now = _clock.UtcNow;

            var scan = new ReceivingScan
            {
                PurchaseOrderId       = order.Id,
                PurchaseOrderDetailId = detail.Id,
                ScanId                = input.ScanId,
                ScanType              = ReceivingScanTypes.Package,
                PackageId             = package.Id,
                MaterialId            = package.MaterialId,
                Quantity              = package.Quantity,
                ScannedByUserId       = _currentUser.UserId!.Value,
                DeviceId              = _currentUser.DeviceId,
                ClientScannedAt       = input.ClientScannedAt,
                Note                  = input.Note?.Trim(),
                CreatedAt             = now,
            };

            scan.Id = await _orders.InsertScanAsync(scan, innerCt);

            await _audit.LogAsync(
                AuditActions.ReceivingScan, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { scan.ScanId, package.PackageNumber, package.Quantity },
                description: $"Scanned receiving package {package.PackageNumber} for PO {order.PONumber}",
                cancellationToken: innerCt);

            var refreshed = await _orders.GetByIdAsync(order.Id, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct);

    /// <summary>
    /// Quét mã vật tư ở cổng nhận hàng (luồng barcode ba bước).
    ///
    /// Cái được quét là mã part in trên thùng, không phải mã kiện: ở cổng nhận
    /// hàng người ta cầm cái thùng chứ không soi từng tem kiện. Một lần quét ăn
    /// đúng một "size" của vật tư chia kiện và ăn một đơn vị với vật tư đếm lẻ.
    ///
    /// Lần quét cuối chỉ ăn phần còn thiếu thay vì ném lỗi vượt đơn: người đứng
    /// ở cổng không có cách nào quét "nửa thùng" cho vừa, báo lỗi lúc đó chỉ làm
    /// tắc tay họ.
    ///
    /// Ghi vào sổ như một lần nhập lẻ (ScanType = Loose, không gắn kiện), vì nó
    /// đúng là thế: số đếm được mà không truy ra kiện nào.
    /// </summary>
    public Task<ReceivingBoardDto> ScanPartAsync(
        int purchaseOrderId, ScanPartRequest input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            // GetForUpdate chứ không GetById: luồng chốt phiếu khóa đơn rồi đọc
            // lần quét đang chờ. Luồng ghi mà không khóa thì chen được vào
            // giữa lúc chốt đọc và lúc chốt đóng dấu (B9).
            var order = await _orders.GetForUpdateAsync(purchaseOrderId, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            var replay = await _orders.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await BuildBoardAsync(order, innerCt);
            }

            EnsureReceivable(order);

            var code = input.MaterialCode?.Trim() ?? string.Empty;

            var detail = order.Details.FirstOrDefault(
                             d => string.Equals(d.MaterialCode, code, StringComparison.OrdinalIgnoreCase))
                         ?? throw new BusinessRuleException(
                                 WarehouseErrors.MaterialNotInRequest,
                                 $"Material {code} is not in purchase order {order.PONumber}.")
                             .With("materialCode", code);

            var pending = await _orders.GetScansAsync(
                order.Id, includeVoided: false, pendingOnly: true, innerCt);

            var pendingForLine = pending
                .Where(s => s.PurchaseOrderDetailId == detail.Id)
                .Sum(s => s.Quantity);

            var remaining = detail.OrderedQuantity - detail.ReceivedQuantity - pendingForLine;

            if (remaining <= 0)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.ExceedsOrdered,
                        $"{detail.MaterialCode} has already been received in full "
                        + $"({detail.OrderedQuantity:N0}).")
                    .With("materialCode", detail.MaterialCode)
                    .With("orderedQuantity", detail.OrderedQuantity);
            }

            // Vật tư chia kiện thì mã part phải ăn vào một kiện có thật, chứ
            // không chỉ cộng một con số: kiện đã sinh QR từ lúc tạo đơn, và lúc
            // chốt phiếu chính những kiện này mới thành hàng trong kho. Bỏ qua
            // chúng là nhập được hàng mà kiện vẫn nằm "chờ về" mãi mãi — lần
            // sau đi lấy hàng sẽ không có kiện nào để lấy.
            var package = await NextExpectedPackageAsync(order, detail, pending, innerCt);

            var quantity = package is not null
                ? Math.Min(package.Quantity, remaining)
                : Math.Min(PartScan.StepFor(detail.PackingRequired, detail.MasterMaterialSize), remaining);

            // Thùng cuối về thiếu so với kiện: ghi phần lẻ, để kiện lại cho lần
            // sau. Gắn vào kiện mà nhận ít hơn số của nó là nói dối cái tem.
            var wholePackage = package is not null && quantity == package.Quantity;

            var now = _clock.UtcNow;

            var scan = new ReceivingScan
            {
                PurchaseOrderId       = order.Id,
                PurchaseOrderDetailId = detail.Id,
                ScanId                = input.ScanId,
                ScanType              = wholePackage ? ReceivingScanTypes.Package : ReceivingScanTypes.Loose,
                PackageId             = wholePackage ? package!.Id : null,
                MaterialId            = detail.MaterialId,
                Quantity              = quantity,
                ScannedByUserId       = _currentUser.UserId!.Value,
                DeviceId              = _currentUser.DeviceId,
                ClientScannedAt       = input.ClientScannedAt,
                Note                  = input.Note?.Trim(),
                CreatedAt             = now,
            };

            scan.Id = await _orders.InsertScanAsync(scan, innerCt);

            await _audit.LogAsync(
                AuditActions.ReceivingScan, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new
                {
                    scan.ScanId, detail.MaterialCode, quantity, type = "Part",
                    packageNumber = wholePackage ? package!.PackageNumber : null,
                },
                description: $"Scanned part {detail.MaterialCode} (+{quantity:N0}) for PO {order.PONumber}",
                cancellationToken: innerCt);

            var refreshed = await _orders.GetByIdAsync(order.Id, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct);

    /// <summary>
    /// Kiện chờ về tiếp theo của một dòng, để quét mã part ăn lần lượt từng
    /// kiện đúng như khi quét từng tem.
    ///
    /// Trả null với vật tư không chia kiện, và cả khi dòng ấy không còn kiện
    /// nào chờ — dữ liệu master có thể bật cờ chia kiện sau khi đơn đã sinh QR.
    /// Lúc đó quét vẫn phải đếm được, chỉ là đếm trơn.
    /// </summary>
    private async Task<Package?> NextExpectedPackageAsync(
        ReceivingOrder order, ReceivingOrderLine detail,
        IReadOnlyList<ReceivingScan> pendingScans, CancellationToken ct)
    {
        if (!detail.PackingRequired)
        {
            return null;
        }

        var scannedIds = pendingScans
            .Where(s => s.PackageId is not null)
            .Select(s => s.PackageId!.Value)
            .ToHashSet();

        var expected = await _packages.SearchAsync(
            new PagedQuery { Page = 1, PageSize = 200, SortBy = "packageNumber" },
            detail.MaterialId, order.WarehouseId, PackageStatuses.Expected, ct);

        // Lọc theo đơn ở đây chứ không ở SP: cùng một vật tư có thể đang chờ về
        // trên nhiều đơn, và kiện của đơn khác không phải hàng của chuyến này.
        return expected.Items
            .Where(p => p.PurchaseOrderId == order.Id && !scannedIds.Contains(p.Id))
            .OrderBy(p => p.PackageNumber, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>
    /// Nhận số lượng lẻ cho vật tư không bắt buộc chia kiện (spec 9.3).
    ///
    /// Vật tư có chia kiện thì không đi đường này: kiện đã sinh sẵn từ lúc gửi
    /// đơn, kể cả kiện lẻ cho phần dư, nên mọi thứ về đều có mã để quét.
    /// </summary>
    public Task<ReceivingBoardDto> ReceiveLooseAsync(
        int purchaseOrderId, ReceiveLooseRequest input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            // GetForUpdate chứ không GetById: luồng chốt phiếu khóa đơn rồi đọc
            // lần quét đang chờ. Luồng ghi mà không khóa thì chen được vào
            // giữa lúc chốt đọc và lúc chốt đóng dấu (B9).
            var order = await _orders.GetForUpdateAsync(purchaseOrderId, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            var replay = await _orders.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await BuildBoardAsync(order, innerCt);
            }

            EnsureReceivable(order);

            if (input.Quantity <= 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Received quantity must be greater than 0.");
            }

            var detail = order.Details.FirstOrDefault(d => d.Id == input.PurchaseOrderDetailId)
                         ?? throw new BusinessRuleException(
                             WarehouseErrors.MaterialNotInRequest,
                             "This line item does not belong to the purchase order being received.");

            if (detail.PackingRequired)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.LooseNotAllowed,
                        $"{detail.MaterialCode} requires packing (pack size {detail.MasterMaterialSize:N0}): "
                        + "please scan the package QR code instead of entering loose quantity.")
                    .With("materialCode", detail.MaterialCode);
            }

            await EnsureWithinOrderedAsync(order, detail, input.Quantity, innerCt);

            var now = _clock.UtcNow;

            var scan = new ReceivingScan
            {
                PurchaseOrderId       = order.Id,
                PurchaseOrderDetailId = detail.Id,
                ScanId                = input.ScanId,
                ScanType              = ReceivingScanTypes.Loose,
                PackageId             = null,
                MaterialId            = detail.MaterialId,
                Quantity              = input.Quantity,
                ScannedByUserId       = _currentUser.UserId!.Value,
                DeviceId              = _currentUser.DeviceId,
                ClientScannedAt       = input.ClientScannedAt,
                Note                  = input.Note?.Trim(),
                CreatedAt             = now,
            };

            scan.Id = await _orders.InsertScanAsync(scan, innerCt);

            await _audit.LogAsync(
                AuditActions.ReceivingScan, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { scan.ScanId, detail.MaterialCode, input.Quantity, type = "Loose" },
                description: $"Received loose {input.Quantity:N0} {detail.MaterialCode} for PO {order.PONumber}",
                cancellationToken: innerCt);

            var refreshed = await _orders.GetByIdAsync(order.Id, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct);

    /// <summary>
    /// Hủy một lần quét chưa chốt.
    ///
    /// Chỉ hủy được khi chưa vào phiếu nhận nào: đã chốt thì tồn kho và sổ cái
    /// đã ghi, và đường lùi phải là bút toán điều chỉnh có audit (spec 10.3).
    /// </summary>
    public Task<ReceivingBoardDto> VoidScanAsync(
        int purchaseOrderId, int scanId, string reason, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            // GetForUpdate chứ không GetById: luồng chốt phiếu khóa đơn rồi đọc
            // lần quét đang chờ. Luồng ghi mà không khóa thì chen được vào
            // giữa lúc chốt đọc và lúc chốt đóng dấu (B9).
            var order = await _orders.GetForUpdateAsync(purchaseOrderId, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Reason is required to void a scan.");
            }

            var scans = await _orders.GetScansAsync(order.Id, includeVoided: true, pendingOnly: false, innerCt);
            var scan  = scans.FirstOrDefault(s => s.Id == scanId)
                        ?? throw new NotFoundException("Scan record not found.");

            if (scan.VoidedAt is not null)
            {
                throw new BusinessRuleException(
                    WarehouseErrors.ScanAlreadyVoided, "This scan has already been voided.");
            }

            if (scan.IsPosted)
            {
                throw new BusinessRuleException(
                    WarehouseErrors.AlreadyIssued,
                    "This scan has already been posted to a goods receipt; please use an inventory adjustment instead.");
            }

            var now      = _clock.UtcNow;
            var affected = await _orders.VoidScanAsync(
                scan.Id, _currentUser.UserId!.Value, reason.Trim(), now, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    WarehouseErrors.ScanAlreadyVoided, "This scan was just processed by another user.");
            }

            await _audit.LogAsync(
                AuditActions.ReceivingScanVoid, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { scan.ScanId, scan.PackageNumber, scan.Quantity, reason },
                description: $"Voided scan {scan.PackageNumber ?? scan.MaterialCode} "
                             + $"for PO {order.PONumber}: {reason.Trim()}",
                cancellationToken: innerCt);

            var refreshed = await _orders.GetByIdAsync(order.Id, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct);

    /// <summary>
    /// Chọn / bỏ chọn lý do nhận thiếu cho một dòng PO (master dbo.ShortageReasons).
    /// Dòng nhận thiếu nhưng đã có lý do được tính là đã xử lý, nhờ vậy kho đóng
    /// được đơn mà không phải chờ nhà cung cấp giao nốt.
    /// </summary>
    public Task<ReceivingBoardDto> SetLineShortageReasonAsync(
        int purchaseOrderId, int detailId, SetReceivingLineShortageReasonRequest input,
        CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var order = await _orders.GetForUpdateAsync(purchaseOrderId, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            EnsureReceivable(order);

            var detail = order.Details.FirstOrDefault(d => d.Id == detailId)
                         ?? throw new BusinessRuleException(
                             ErrorCodes.ValidationFailed,
                             "This line does not belong to the purchase order being received.");

            ShortageReason? reason = null;

            if (input.ShortageReasonId is int reasonId)
            {
                if (detail.ReceivedQuantity >= detail.OrderedQuantity)
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        $"{detail.MaterialCode} has been received in full; no shortage reason is needed.");
                }

                reason = await _catalog.GetShortageReasonByIdAsync(reasonId, innerCt)
                         ?? throw new NotFoundException(AuditEntityTypes.ShortageReason, reasonId);

                if (!reason.IsActive)
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        $"Shortage reason {reason.Code} is no longer in use.");
                }

                if (reason.Scope is not (ShortageReasonScopes.Receiving or ShortageReasonScopes.Both))
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        $"Shortage reason {reason.Code} does not apply to receiving.");
                }
            }

            await _orders.SetLineShortageReasonAsync(detail.Id, input.ShortageReasonId, innerCt);

            await _audit.LogAsync(
                AuditActions.Update, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { order.PONumber, detail.MaterialCode, shortageReason = reason?.Code },
                description: reason is null
                    ? $"Cleared shortage reason on {detail.MaterialCode} of PO {order.PONumber}"
                    : $"Shortage reason {reason.Code} ({reason.NameEn}) set on {detail.MaterialCode} of PO {order.PONumber}",
                cancellationToken: innerCt);

            var refreshed = await _orders.GetByIdAsync(order.Id, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct);

    /// <summary>
    /// Đặt thẳng số thực nhận cho một dòng — đường vào của màn tablet, nơi người
    /// ở kho gõ con số chứ không quét QR.
    ///
    /// Kiện của đơn mua đã sinh sẵn từ lúc gửi đơn, nên ở đây backend nhận lần
    /// lượt từng kiện Expected cho tới khi đủ con số. Kiện cuối nếu chỉ nhận
    /// một phần thì số lượng của chính kiện ấy được hạ xuống đúng phần thực
    /// nhận — thùng nhà cung cấp giao hụt thì mã kiện phải nói đúng nó đựng bao
    /// nhiêu, chứ không để một cái vỏ ghi sai.
    /// </summary>
    public Task<ReceivingBoardDto> SetLineActualQuantityAsync(
        int purchaseOrderId, int detailId, SetReceivingLineActualQuantityRequest input,
        CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var order = await _orders.GetForUpdateAsync(purchaseOrderId, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            EnsureReceivable(order);

            var detail = order.Details.FirstOrDefault(d => d.Id == detailId)
                         ?? throw new BusinessRuleException(
                             WarehouseErrors.MaterialNotInRequest,
                             "This line item does not belong to the purchase order being received.");

            var target = input.Quantity;

            if (target < 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Actual quantity cannot be negative.");
            }

            if (target > detail.OrderedQuantity)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.ExceedsOrdered,
                        $"{detail.MaterialCode}: actual {target:N0} exceeds the ordered "
                        + $"{detail.OrderedQuantity:N0}.")
                    .With("materialCode", detail.MaterialCode)
                    .With("orderedQuantity", detail.OrderedQuantity);
            }

            // Phần đã chốt thành phiếu nhận rồi thì không sửa ở đây được nữa:
            // tồn kho đã cộng, sổ cái đã ghi.
            if (target < detail.ReceivedQuantity)
            {
                throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        $"{detail.MaterialCode}: {detail.ReceivedQuantity:N0} has already been confirmed into "
                        + "stock and cannot be lowered here.")
                    .With("materialCode", detail.MaterialCode)
                    .With("receivedQuantity", detail.ReceivedQuantity);
            }

            var now     = _clock.UtcNow;
            var pending = (await _orders.GetScansAsync(order.Id, includeVoided: false, pendingOnly: true, innerCt))
                .Where(s => s.PurchaseOrderDetailId == detail.Id)
                .ToList();

            var scanned = pending.Sum(s => s.Quantity);
            var desired = target - detail.ReceivedQuantity;

            if (desired < scanned)
            {
                foreach (var scan in pending.OrderByDescending(s => s.Id))
                {
                    if (scanned <= desired)
                    {
                        break;
                    }

                    var voided = await _orders.VoidScanAsync(
                        scan.Id, _currentUser.UserId!.Value, "Actual quantity lowered on the tablet.",
                        now, innerCt);

                    if (voided == 0)
                    {
                        continue;
                    }

                    scanned -= scan.Quantity;
                }
            }

            if (desired > scanned)
            {
                await AddReceivedQuantityAsync(order, detail, desired - scanned, now, innerCt);
            }

            await _audit.LogAsync(
                AuditActions.ReceivingScan, AuditEntityTypes.PurchaseOrder, order.Id,
                newValue: new { detail.MaterialCode, actualQuantity = target, entry = "Manual" },
                description: $"Set actual {target:N0} {detail.MaterialCode} on PO {order.PONumber}",
                cancellationToken: innerCt);

            var refreshed = await _orders.GetByIdAsync(order.Id, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct);

    /// <summary>
    /// Nhận thêm <paramref name="delta"/> cho một dòng bằng cách lấy lần lượt
    /// các kiện Expected của đơn. Kiện cuối nhận một phần thì hạ số lượng của
    /// kiện ấy xuống đúng phần thực nhận.
    /// </summary>
    private async Task AddReceivedQuantityAsync(
        ReceivingOrder order, ReceivingOrderLine detail, decimal delta, DateTime now, CancellationToken ct)
    {
        if (!detail.PackingRequired)
        {
            await InsertManualScanAsync(order, detail, null, delta, now, ct);
            return;
        }

        var allPackages = await _orders.GetPackagesByOrderAsync(order.Id, ct);

        var packages = allPackages
            .Where(p => p.MaterialId == detail.MaterialId && p.Status == PackageStatuses.Expected)
            .OrderBy(p => p.PackageNumber)
            .ToList();

        var nextSequence = NextPackageSequence(order, allPackages);
        var remaining    = delta;

        foreach (var package in packages)
        {
            if (remaining <= 0)
            {
                break;
            }

            if (await _orders.GetActiveScanForPackageAsync(package.Id, ct) is not null)
            {
                continue;
            }

            var take = Math.Min(package.Quantity, remaining);

            if (take < package.Quantity)
            {
                var shortfall = package.Quantity - take;
                var affected  = await _packages.SetExpectedQuantityAsync(
                    package.Id, package.Quantity, take, now, ct);

                if (affected == 0)
                {
                    throw new ConflictException(
                            WarehouseErrors.PackageNotAvailable,
                            $"Package {package.PackageNumber} was just changed by another user.")
                        .With("packageNumber", package.PackageNumber);
                }

                // Phần chưa về vẫn phải có một kiện giữ chỗ. Không có nó thì
                // hạ kiện 10 xuống 6 làm 4 đơn vị biến mất khỏi đơn: sửa lại
                // thành 10 sẽ báo "chỉ khớp được 6", và phần nhà cung cấp còn
                // nợ thì không còn dấu vết nào trên đơn.
                await _orders.InsertPackageAsync(new Package
                {
                    PackageNumber   = $"{order.PONumber}-{nextSequence++:D2}",
                    MaterialId      = detail.MaterialId,
                    WarehouseId     = order.WarehouseId,
                    BinId           = order.BinId,
                    Quantity        = shortfall,
                    Status          = PackageStatuses.Expected,
                    PurchaseOrderId = order.Id,
                }, ct);
            }

            await InsertManualScanAsync(order, detail, package.Id, take, now, ct);
            remaining -= take;
        }

        if (remaining > 0)
        {
            throw new BusinessRuleException(
                    WarehouseErrors.PackageNotExpected,
                    $"{detail.MaterialCode}: only {delta - remaining:N0} of {delta:N0} could be matched to "
                    + "packages still expected on this order.")
                .With("materialCode", detail.MaterialCode)
                .With("shortQuantity", remaining);
        }
    }

    /// <summary>
    /// Số thứ tự kiện kế tiếp của một đơn. Kiện của đơn đánh số
    /// <c>{PONumber}-{nn}</c> lúc gửi nhà cung cấp; kiện tách thêm sau này đi
    /// tiếp dãy ấy để mã không đụng nhau.
    /// </summary>
    private static int NextPackageSequence(ReceivingOrder order, IEnumerable<Package> packages)
    {
        var prefix = $"{order.PONumber}-";
        var max    = 0;

        foreach (var package in packages)
        {
            if (package.PackageNumber.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(package.PackageNumber[prefix.Length..], out var sequence)
                && sequence > max)
            {
                max = sequence;
            }
        }

        return max + 1;
    }

    private async Task InsertManualScanAsync(
        ReceivingOrder order, ReceivingOrderLine detail, int? packageId, decimal quantity,
        DateTime now, CancellationToken ct)
    {
        var scan = new ReceivingScan
        {
            PurchaseOrderId       = order.Id,
            PurchaseOrderDetailId = detail.Id,
            ScanId                = Guid.NewGuid(),
            ScanType              = packageId is null ? ReceivingScanTypes.Loose : ReceivingScanTypes.Package,
            PackageId             = packageId,
            MaterialId            = detail.MaterialId,
            Quantity              = quantity,
            ScannedByUserId       = _currentUser.UserId!.Value,
            DeviceId              = _currentUser.DeviceId,
            Note                  = "Manual entry",
            CreatedAt             = now,
        };

        scan.Id = await _orders.InsertScanAsync(scan, ct);
    }

    /// <summary>
    /// Chốt những gì đã quét thành một phiếu nhận: tạo lô, cộng tồn, ghi sổ cái
    /// và đẩy trạng thái đơn (spec 9.1 bước cuối, 9.3).
    ///
    /// Một lần chốt sinh một lô cho mỗi dòng hàng, nên FIFO có mốc ngày riêng
    /// cho từng đợt về — đúng điều spec 7.5 cần để ví dụ nhiều lô chạy được.
    /// </summary>
    public Task<GoodsReceiptDto> ConfirmAsync(
        int purchaseOrderId, ConfirmReceivingRequest input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var order = await _orders.GetForUpdateAsync(purchaseOrderId, innerCt)
                        ?? throw new NotFoundException("Purchase order not found.");

            EnsureReceivable(order);

            var pending = await _orders.GetScansAsync(
                order.Id, includeVoided: false, pendingOnly: true, innerCt);

            var alreadyReceived = order.Details.Sum(d => d.ReceivedQuantity);

            // Đóng đơn thiếu không cần có hàng mới: nhà cung cấp giao một đợt
            // rồi báo không giao nốt là chuyện thường. Nhưng đơn chưa nhận được
            // gì thì đóng thiếu là sai việc — cái cần làm là huỷ đơn.
            if (pending.Count == 0 && !(input.CloseShort && alreadyReceived > 0))
            {
                throw new BusinessRuleException(
                    WarehouseErrors.NothingReceived,
                    input.CloseShort
                        ? "Nothing has been received on this purchase order yet. Cancel the order instead of closing it short."
                        : "Nothing has been scanned to confirm. Please scan packages or enter loose quantities first.");
            }

            if (input.CloseShort)
            {
                // Đóng đơn khi chưa nhận đủ: mọi dòng thiếu phải có lý do, kể cả
                // phần đang chờ chốt trong lần quét này.
                var pendingByDetail = pending
                    .GroupBy(s => s.PurchaseOrderDetailId)
                    .ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));

                var unexplained = order.Details
                    .Where(d => d.ReceivedQuantity + pendingByDetail.GetValueOrDefault(d.Id, 0) < d.OrderedQuantity
                                && d.ShortageReasonId is null)
                    .ToList();

                if (unexplained.Count > 0)
                {
                    throw new BusinessRuleException(
                            ErrorCodes.ReasonRequired,
                            "Every short line needs a shortage reason before the purchase order can be closed.")
                        .With("linesMissingReason", unexplained.Select(d => d.MaterialCode));
                }
            }

            var now         = _clock.UtcNow;
            var receiptDate = input.ReceiptDate ?? DateOnly.FromDateTime(now);

            if (pending.Count == 0)
            {
                // Không có hàng nào vào kho ở bước này, nên không sinh phiếu
                // nhập: một phiếu nhập rỗng là nói dối về một chuyến giao không
                // có thật. Chỉ khép đơn lại và ghi nhật ký.
                var earlier = await _orders.GetReceiptsByOrderAsync(order.Id, innerCt);

                if (earlier.Count == 0)
                {
                    throw new BusinessRuleException(
                        WarehouseErrors.NothingReceived,
                        "This purchase order has no goods receipt to close against.");
                }

                await AdvanceOrderStatusAsync(order, now, closeShort: true, innerCt);

                await _audit.LogAsync(
                    AuditActions.ConfirmReceiving, AuditEntityTypes.PurchaseOrder, order.Id,
                    newValue: new { order.PONumber, closedShort = true, receivedQuantity = alreadyReceived },
                    description: $"Closed PO {order.PONumber} short at {alreadyReceived:N0} received; "
                                 + "every short line carries a reason",
                    cancellationToken: innerCt);

                await PublishProgressAsync(order.Id, now, innerCt);

                return ToDto(earlier.OrderByDescending(r => r.ReceivedAt).First());
            }

            var receipt = new GoodsReceipt
            {
                ReceiptNumber    = await _orders.NextReceiptNumberAsync(now, innerCt),
                PurchaseOrderId  = order.Id,
                WarehouseId      = order.WarehouseId,
                BinId            = order.BinId,
                ReceivedByUserId = _currentUser.UserId!.Value,
                ReceivedAt       = now,
                ReceiptDate      = receiptDate,
                Notes            = input.Notes?.Trim(),
                DeviceId         = _currentUser.DeviceId,
            };

            receipt.Id = await _orders.InsertReceiptAsync(receipt, innerCt);

            decimal totalQuantity = 0;
            decimal totalAmount   = 0;

            // Gộp theo dòng hàng: một dòng một lô, dù người ở kho quét bao nhiêu
            // kiện. Nếu mỗi kiện một lô thì FIFO sẽ có hàng chục lô cùng ngày,
            // cùng giá, chỉ khác số — không ai đọc nổi.
            foreach (var group in pending.GroupBy(s => s.PurchaseOrderDetailId))
            {
                var detail = await _orders.GetDetailForUpdateAsync(group.Key, innerCt)
                             ?? throw new NotFoundException("Purchase order line item not found.");

                var quantity = group.Sum(s => s.Quantity);

                // Cộng số đã nhận kèm điều kiện không vượt số đặt ngay trong
                // câu UPDATE: đây là chốt chặn cuối, sau mọi kiểm tra ở trên.
                var affected = await _orders.AddReceivedQuantityAsync(detail.Id, quantity, innerCt);

                if (affected == 0)
                {
                    throw new BusinessRuleException(
                            WarehouseErrors.ExceedsOrdered,
                            $"Receiving {quantity:N0} {detail.MaterialCode} exceeds ordered quantity: "
                            + $"already received {detail.ReceivedQuantity:N0} of {detail.OrderedQuantity:N0}.")
                        .With("materialCode", detail.MaterialCode)
                        .With("orderedQuantity", detail.OrderedQuantity)
                        .With("receivedQuantity", detail.ReceivedQuantity);
                }

                var lotNumber = $"{receipt.ReceiptNumber}-{detail.LineNumber:D2}";

                var (lot, _) = await _inventory.ReceiveAsync(
                    detail.MaterialId, order.WarehouseId, order.BinId,
                    lotNumber, receiptDate, quantity, detail.UnitPrice,
                    InventoryReferenceTypes.GoodsReceipt, receipt.Id, receipt.ReceiptNumber,
                    $"Received against PO {order.PONumber}", innerCt);

                await _orders.InsertReceiptDetailAsync(new GoodsReceiptDetail
                {
                    GoodsReceiptId        = receipt.Id,
                    PurchaseOrderDetailId = detail.Id,
                    MaterialId            = detail.MaterialId,
                    LotId                 = lot.Id,
                    Quantity              = quantity,
                    UnitCost              = detail.UnitPrice,
                    LineAmount            = quantity * detail.UnitPrice,
                }, innerCt);

                // Kiện được quét giờ mới thành hàng thật: gắn vào lô vừa tạo và
                // chuyển sang sẵn sàng. Trước lúc này chúng chỉ là mã trên giấy.
                foreach (var scan in group.Where(s => s.PackageId is not null))
                {
                    var received = await _orders.ReceivePackageAsync(
                        scan.PackageId!.Value, lot.Id, order.BinId, now, innerCt);

                    if (received == 0)
                    {
                        throw new ConflictException(
                                WarehouseErrors.PackageNotExpected,
                                $"Package {scan.PackageNumber} changed status after scanning.")
                            .With("packageNumber", scan.PackageNumber);
                    }
                }

                totalQuantity += quantity;
                totalAmount   += quantity * detail.UnitPrice;
            }

            await _orders.UpdateReceiptTotalsAsync(receipt.Id, totalQuantity, totalAmount, innerCt);
            // Đóng dấu đúng những lần quét vừa cộng ở trên, theo Id. Số dòng
            // đổi phải khớp; lệch nghĩa là có người khác vừa chạm vào chúng.
            var postedIds = pending.Select(s => s.Id).ToList();
            var posted    = await _orders.PostScansAsync(order.Id, receipt.Id, postedIds, innerCt);

            if (posted != postedIds.Count)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict,
                    "Scans on this purchase order changed while the receipt was being confirmed. "
                    + "Please reload the board and confirm again.");
            }

            await AdvanceOrderStatusAsync(order, now, input.CloseShort, innerCt);

            await _audit.LogAsync(
                AuditActions.ConfirmReceiving, AuditEntityTypes.GoodsReceipt, receipt.Id,
                newValue: new { receipt.ReceiptNumber, order.PONumber, totalQuantity, totalAmount },
                description: $"Confirmed goods receipt {receipt.ReceiptNumber} for PO {order.PONumber}: "
                             + $"{totalQuantity:N0} units",
                cancellationToken: innerCt);

            _logger.LogInformation(
                "Phiếu nhập {ReceiptNumber} của đơn {PONumber}: {Quantity} đơn vị, {Amount}.",
                receipt.ReceiptNumber, order.PONumber, totalQuantity, totalAmount);

            await PublishProgressAsync(order.Id, now, innerCt);

            var receipts = await _orders.GetReceiptsByOrderAsync(order.Id, innerCt);

            return ToDto(receipts.First(r => r.Id == receipt.Id));
        }, cancellationToken: ct);

    // ---------------------------------------------------------- hỗ trợ --

    /// <summary>
    /// Đẩy trạng thái đơn theo tiến độ nhận: còn thiếu thì PartiallyReceived,
    /// đủ thì Completed (spec 9.3, P4.6).
    /// </summary>
    private async Task AdvanceOrderStatusAsync(
        ReceivingOrder order, DateTime now, bool closeShort, CancellationToken ct)
    {
        var refreshed = await _orders.GetByIdAsync(order.Id, ct);

        if (refreshed is null)
        {
            return;
        }

        // Đóng thiếu: dòng chưa nhận đủ vẫn được coi là xong nếu đã có lý do từ
        // master, nên đơn chuyển thẳng sang Completed thay vì chờ giao nốt.
        var complete = refreshed.Details.All(d =>
            d.ReceivedQuantity >= d.OrderedQuantity
            || (closeShort && d.ShortageReasonId is not null));
        var target   = complete
            ? ReceivingOrderStatuses.Completed
            : ReceivingOrderStatuses.PartiallyReceived;

        if (refreshed.Status == target)
        {
            return;
        }

        await _orders.ChangeStatusAsync(order.Id, refreshed.Status, target, now, null, ct);
    }

    /// <summary>Báo Procurement số lũy kế, cùng transaction với phiếu nhập và tồn kho.</summary>
    private async Task PublishProgressAsync(int orderId, DateTime now, CancellationToken ct)
    {
        var order    = (await _orders.GetByIdAsync(orderId, ct))!;
        var packages = await _orders.GetPackagesByOrderAsync(orderId, ct);

        await _outbox.EnqueueAsync(new PurchaseOrderReceived(
            orderId, order.Status, now,
            [.. order.Details.Select(d => new PurchaseOrderLineReceived(
                d.Id, d.ReceivedQuantity, packages.Count(p => p.MaterialId == d.MaterialId)))],
            new EventActor(_currentUser.UserId, _currentUser.UserName)), ct);
    }

    private static void EnsureReceivable(ReceivingOrder order)
    {
        if (!ReceivingOrderStatuses.IsReceivable(order.Status))
        {
            throw new BusinessRuleException(
                    WarehouseErrors.PoNotReceivable,
                    $"Purchase order {order.PONumber} is in "
                    + $"'{ReceivingOrderStatuses.Label(order.Status)}' status and cannot receive goods yet. "
                    + "Only purchase orders sent to the supplier can be received.")
                .With("status", order.Status);
        }
    }

    /// <summary>
    /// Chặn nhận vượt số đặt ngay lúc quét (spec 9.3).
    ///
    /// Tính cả phần đã quét mà chưa chốt, nếu không thì quét thừa cứ nhận hết
    /// rồi mới vỡ ở bước chốt, sau khi người ở kho đã dỡ xong cả xe hàng.
    /// </summary>
    private async Task EnsureWithinOrderedAsync(
        ReceivingOrder order, ReceivingOrderLine detail, decimal adding, CancellationToken ct)
    {
        var pending = await _orders.GetScansAsync(
            order.Id, includeVoided: false, pendingOnly: true, ct);

        var pendingForLine = pending
            .Where(s => s.PurchaseOrderDetailId == detail.Id)
            .Sum(s => s.Quantity);

        var total = detail.ReceivedQuantity + pendingForLine + adding;

        if (total > detail.OrderedQuantity)
        {
            throw new BusinessRuleException(
                    WarehouseErrors.ExceedsOrdered,
                    $"Receiving {adding:N0} more exceeds ordered quantity for {detail.MaterialCode}: "
                    + $"received {detail.ReceivedQuantity:N0}, pending {pendingForLine:N0}, "
                    + $"ordered {detail.OrderedQuantity:N0}.")
                .With("materialCode", detail.MaterialCode)
                .With("orderedQuantity", detail.OrderedQuantity)
                .With("receivedQuantity", detail.ReceivedQuantity)
                .With("pendingQuantity", pendingForLine);
        }
    }

    private async Task<ReceivingBoardDto> BuildBoardAsync(ReceivingOrder order, CancellationToken ct)
    {
        // Gom LineMetrics (pending + expected packages), pending scans và receipts
        // trong 1 SP duy nhất thay vì 3 round-trip + 3 vòng GroupBy/HashSet (Phương án B).
        var board      = await _orders.GetReceivingBoardDataAsync(order.Id, ct);
        var pending    = board.PendingScans;
        var receipts   = board.Receipts;
        var metricById = board.LineMetrics.ToDictionary(m => m.PurchaseOrderDetailId);

        var lines = order.Details
            .OrderBy(d => d.LineNumber)
            .Select(d =>
            {
                metricById.TryGetValue(d.Id, out var metric);
                var pendingQuantity = metric?.PendingQuantity ?? 0m;
                // Đủ hàng = đã nhận + đang chờ chốt >= số đặt.
                var isFull          = d.ReceivedQuantity + pendingQuantity >= d.OrderedQuantity;

                return new ReceivingLineDto(
                    d.Id, d.MaterialId,
                    d.MaterialCode ?? string.Empty, d.MaterialName ?? string.Empty, d.UomCode ?? string.Empty,
                    d.PackingRequired, d.MasterMaterialSize,
                    d.OrderedQuantity, d.ReceivedQuantity,
                    pendingQuantity,
                    d.RemainingQuantity,
                    metric?.ExpectedPackagesRemaining ?? 0,
                    metric?.ShortageReasonId,
                    metric?.ShortageReasonCode,
                    metric?.ShortageReasonName,
                    metric?.ShortageReasonNameVi,
                    IsSettled: isFull || metric?.ShortageReasonId is not null);
            })
            .ToList();

        var ordered  = order.Details.Sum(d => d.OrderedQuantity);
        var received = order.Details.Sum(d => d.ReceivedQuantity);

        var shortLines        = lines.Where(l => l.ReceivedQuantity + l.PendingQuantity < l.OrderedQuantity).ToList();
        var settledShortCount = shortLines.Count(l => l.ShortageReasonId is not null);

        return new ReceivingBoardDto(
            order.Id, order.PONumber, order.SupplierName,
            order.WarehouseCode ?? string.Empty, order.BinCode,
            order.Status, ReceivingOrderStatuses.Label(order.Status),
            CanReceive: ReceivingOrderStatuses.IsReceivable(order.Status),
            CanConfirm: ReceivingOrderStatuses.IsReceivable(order.Status) && pending.Count > 0,
            // Đóng đơn thiếu: còn nhận được, có hàng chờ chốt, và mọi dòng thiếu
            // đều đã chọn lý do từ master.
            // Đóng đơn thiếu được cả khi không còn gì chờ chốt, miễn đã nhận
            // được một phần: nhà cung cấp báo không giao nốt thì kho phải khép
            // được đơn mà không phải quét thêm thứ gì.
            CanCloseShort: ReceivingOrderStatuses.IsReceivable(order.Status)
                           && (pending.Count > 0 || received > 0)
                           && shortLines.Count > 0 && settledShortCount == shortLines.Count,
            ShortLineCount: shortLines.Count,
            SettledShortLineCount: settledShortCount,
            ordered, received, pending.Sum(s => s.Quantity),
            ordered <= 0 ? 0 : Math.Round(received / ordered * 100, 1),
            lines,
            [.. pending.Select(ToDto)],
            [.. receipts.Select(ToDto)]);
    }

    private static ReceivingScanDto ToDto(ReceivingScan scan) =>
        new(scan.Id, scan.ScanId, scan.ScanType, scan.PackageNumber, scan.PurchaseOrderDetailId,
            scan.MaterialCode ?? string.Empty, scan.Quantity, scan.IsPosted,
            scan.ScannedByFullName ?? string.Empty, scan.CreatedAt, scan.VoidedAt, scan.VoidReason);

    private static GoodsReceiptDto ToDto(GoodsReceipt receipt) =>
        new(receipt.Id, receipt.ReceiptNumber, receipt.PurchaseOrderId, receipt.PONumber ?? string.Empty,
            string.Empty, null, receipt.ReceiptDate, receipt.ReceivedAt,
            receipt.ReceivedByFullName ?? string.Empty,
            receipt.TotalQuantity, receipt.TotalAmount, receipt.Notes,
            [.. receipt.Details.Select(d => new GoodsReceiptLineDto(
                d.PurchaseOrderDetailId,
                d.MaterialCode ?? string.Empty, d.MaterialName ?? string.Empty,
                d.LotNumber ?? string.Empty, d.Quantity, d.UnitCost, d.LineAmount))]);
}
