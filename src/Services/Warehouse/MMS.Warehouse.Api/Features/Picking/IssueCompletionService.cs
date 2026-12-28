using Microsoft.Extensions.Logging;

namespace MMS.Warehouse.Features.Picking;

/// <summary>Chốt xuất kho: trừ tồn và báo Requisition trong một transaction. Một phiếu xuất một lần nhờ UNIQUE trên IssueTransactions.</summary>
public sealed class IssueCompletionService(
    IPickingRepository picking,
    IPackageRepository packages,
    IPickOrderRepository requests,
    InventoryService inventory,
    LowStockDetector lowStock,
    IShortageReasonRepository catalog,
    IOutbox outbox,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IAuditService audit,
    IDateTimeProvider clock,
    ILogger<IssueCompletionService> logger,
    PickingBoardService board,
    PickingSessionGuard guard)
{
    private readonly IPickingRepository _picking = picking;
    private readonly IPackageRepository _packages = packages;
    private readonly IPickOrderRepository _requests = requests;
    private readonly InventoryService _inventory = inventory;
    private readonly LowStockDetector _lowStock = lowStock;
    private readonly IShortageReasonRepository _catalog = catalog;
    private readonly IOutbox _outbox = outbox;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IAuditService _audit = audit;
    private readonly IDateTimeProvider _clock = clock;
    private readonly ILogger<IssueCompletionService> _logger = logger;
    private readonly PickingBoardService _board = board;
    private readonly PickingSessionGuard _guard = guard;

    // ----------------------------------------------------------- hoàn tất --

    /// <summary>
    /// Hoàn tất xuất kho (spec 7.2 bước 12-14).
    ///
    /// Tất cả trong một transaction: phiếu xuất, phân bổ theo lô, trừ tồn, ghi
    /// sổ cái, chốt ngân sách, đổi trạng thái, thả phiên. Lỗi ở bất kỳ bước nào
    /// thì không có bước nào xảy ra — nửa vời ở đây nghĩa là hàng đã rời kho mà
    /// sổ sách không biết, hoặc ngược lại.
    /// </summary>
    public Task<PickingBoardDto> CompleteAsync(
        int requestId, CompleteIssueRequest input, CancellationToken ct = default) =>
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            if (await _picking.GetTransactionByRequestAsync(requestId, innerCt) is not null)
            {
                throw new ConflictException(
                    WarehouseErrors.AlreadyIssued, $"Issue request {request.RequestNumber} has already been issued.");
            }

            var session = await RequireCompleterSessionAsync(request, input.CloseShort, innerCt);
            var scans   = await _picking.GetScansAsync(requestId, includeVoided: false, innerCt);

            if (scans.Count == 0)
            {
                throw new BusinessRuleException(
                    WarehouseErrors.NothingPicked, "Nothing has been scanned yet; cannot complete issue.");
            }

            var scannedByDetail = scans
                .GroupBy(s => s.IssueRequestDetailId)
                .ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));

            var shortLines = request.Details
                .Where(d => scannedByDetail.GetValueOrDefault(d.Id, 0) < d.RequestedQuantity)
                .ToList();

            if (shortLines.Count > 0 && !input.CloseShort)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.PickingIncomplete,
                        "Some lines have not been fully picked. Continue picking or short-close with a reason.")
                    .With("shortLines", shortLines.Select(d => new
                    {
                        d.MaterialCode,
                        requested = d.RequestedQuantity,
                        scanned   = scannedByDetail.GetValueOrDefault(d.Id, 0),
                    }));
            }

            // OQ-12: đóng khi chưa lấy đủ bắt buộc có lý do. Cách chuẩn là mỗi
            // dòng thiếu chọn một lý do từ master (dbo.ShortageReasons) ngay
            // trên tablet; ô lý do chung của hộp thoại Close Short vẫn nhận cho
            // trường hợp đóng nhanh trên PC.
            var lineReasons = new Dictionary<int, ShortageReason>();

            if (input.CloseShort && shortLines.Count > 0)
            {
                foreach (var line in shortLines.Where(l => l.ShortageReasonId is not null))
                {
                    var reason = await _catalog.GetShortageReasonByIdAsync(line.ShortageReasonId!.Value, innerCt);

                    if (reason is not null)
                    {
                        lineReasons[line.Id] = reason;
                    }
                }

                var unexplained = shortLines.Where(l => !lineReasons.ContainsKey(l.Id)).ToList();

                if (unexplained.Count > 0 && string.IsNullOrWhiteSpace(input.Reason))
                {
                    throw new BusinessRuleException(
                            ErrorCodes.ReasonRequired,
                            "Every short line needs a shortage reason before the issue can be closed.")
                        .With("linesMissingReason", unexplained.Select(d => d.MaterialCode));
                }
            }

            var now           = _clock.UtcNow;
            var isShortClosed = shortLines.Count > 0;

            // Lý do ghi lên phiếu: ưu tiên ô lý do chung người dùng gõ, không có
            // thì gộp lý do từng dòng lại cho người đọc phiếu hiểu vì sao thiếu.
            var closingReason = !string.IsNullOrWhiteSpace(input.Reason)
                ? input.Reason.Trim()
                : lineReasons.Count == 0
                    ? null
                    : string.Join("; ", shortLines
                        .Where(d => lineReasons.ContainsKey(d.Id))
                        .Select(d => $"{d.MaterialCode}: {lineReasons[d.Id].NameEn}"));
            var transaction   = new IssueTransaction
            {
                TransactionNumber = await _picking.NextTransactionNumberAsync(now, innerCt),
                IssueRequestId    = requestId,
                WarehouseId       = request.WarehouseId,
                IssuedByUserId    = _currentUser.UserId!.Value,
                TransactionDate   = now,
                TotalQuantity     = 0,
                TotalAmount       = 0,
                IsShortClosed     = isShortClosed,
                ClosingReason     = isShortClosed ? closingReason : null,
                CreatedAt         = now,
            };

            transaction.Id = await _picking.InsertTransactionAsync(transaction, innerCt);

            // Khóa kiện trước, lô sau: lúc quét cũng theo thứ tự này (kiện, rồi khóa ngoại sang lô).
            // Làm ngược lại thì một người quét và một người hoàn tất trên cùng lô khóa chéo nhau.
            await _packages.LockAsync(scans.Select(s => s.PackageId).OfType<int>(), innerCt);

            decimal totalQuantity = 0;
            decimal totalAmount   = 0;
            decimal issuedBudget  = 0;

            // Cùng thứ tự vật tư giữa các phiếu để hai phiếu nhiều dòng không khóa chéo nhau.
            foreach (var detail in request.Details.OrderBy(d => d.MaterialId))
            {
                var quantity = scannedByDetail.GetValueOrDefault(detail.Id, 0);

                if (quantity <= 0)
                {
                    continue;
                }

                var allocations = await AllocateAsync(detail, request.WarehouseId, scans, innerCt);

                await _inventory.IssueAsync(
                    detail.MaterialId, request.WarehouseId, allocations,
                    InventoryReferenceTypes.IssueTransaction, transaction.Id,
                    transaction.TransactionNumber,
                    $"Issued for request {request.RequestNumber}", innerCt);

                foreach (var allocation in allocations)
                {
                    await _picking.InsertTransactionLineAsync(new IssueTransactionLine
                    {
                        IssueTransactionId   = transaction.Id,
                        IssueRequestDetailId = detail.Id,
                        MaterialId           = detail.MaterialId,
                        WarehouseId          = request.WarehouseId,
                        LotId                = allocation.LotId,
                        BinId                = null,
                        Quantity             = allocation.Quantity,
                        UnitCost             = allocation.UnitCost,
                        UnitPrice            = detail.UnitPrice,
                        Amount               = decimal.Round(allocation.Quantity * detail.UnitPrice, 2),
                        CreatedAt            = now,
                    }, innerCt);
                }

                await _picking.AddIssuedQuantityAsync(detail.Id, quantity, innerCt);

                var amount = decimal.Round(quantity * detail.UnitPrice, 2);

                totalQuantity += quantity;
                totalAmount   += amount;

                if (detail.BudgetRequired)
                {
                    issuedBudget += amount;
                }
            }

            await _picking.UpdateTransactionTotalsAsync(transaction.Id, totalQuantity, totalAmount, innerCt);

            transaction.TotalQuantity = totalQuantity;
            transaction.TotalAmount   = totalAmount;

            await MarkScannedPackagesIssuedAsync(scans, now, innerCt);

            await _picking.ReleaseSessionAsync(
                session.Id, PickingReleaseTypes.Completed, _currentUser.UserId, null, now, innerCt);

            var affected = await _requests.ChangeFulfillmentStatusAsync(
                requestId, request.FulfillmentStatus, PickOrderFulfillment.Completed,
                totalAmount, now, isShortClosed ? closingReason : null, now, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict, "Request status was just modified by another user.");
            }

            await _audit.LogAsync(
                isShortClosed ? AuditActions.CloseShort : AuditActions.CompleteIssue,
                AuditEntityTypes.IssueTransaction, transaction.Id,
                newValue: new
                {
                    transaction.TransactionNumber,
                    request.RequestNumber,
                    totalQuantity,
                    totalAmount,
                    issuedBudget,
                    refunded = request.BudgetAmount - issuedBudget,
                    isShortClosed,
                    reason = closingReason,
                    lineReasons = lineReasons.Count == 0 ? null : shortLines
                        .Where(d => lineReasons.ContainsKey(d.Id))
                        .Select(d => new { d.MaterialCode, code = lineReasons[d.Id].Code, lineReasons[d.Id].NameEn }),
                },
                description: isShortClosed
                    ? $"Short-closed issue request {request.RequestNumber}: {closingReason}"
                    : $"Completed goods issue for request {request.RequestNumber}",
                cancellationToken: innerCt);

            _logger.LogInformation(
                "Xuất kho {TransactionNumber} cho {RequestNumber}: {Quantity} đơn vị, {Amount:N0} đồng, đóng thiếu={Short}.",
                transaction.TransactionNumber, request.RequestNumber, totalQuantity, totalAmount, isShortClosed);

            await _lowStock.CheckAsync(request.WarehouseId, scans.Select(s => s.MaterialId), innerCt);

            // Trừ tồn và event này cùng commit. Requisition nhận để quyết toán ngân sách.
            await _outbox.EnqueueAsync(new GoodsIssued(
                requestId, transaction.TransactionNumber, now, isShortClosed, closingReason,
                [.. request.Details
                    .Where(d => scannedByDetail.GetValueOrDefault(d.Id, 0) > 0)
                    .Select(d => new IssuedLine(d.Id, scannedByDetail[d.Id]))],
                new EventActor(_currentUser.UserId, _currentUser.UserName)), innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await _board.BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    // --------------------------------------------------------------- nội bộ --

    /// <summary>
    /// Phân bổ số đã quét của một dòng vào các lô.
    ///
    /// Hai nguồn khác hẳn nhau: kiện đã quét mang sẵn lô của nó, không có gì để
    /// chọn; phần nhập lẻ mới do FIFO quyết, và phải trừ đi phần các kiện đã
    /// chiếm trước khi tính, nếu không cùng một số lượng bị đếm hai lần.
    /// </summary>
    private async Task<IReadOnlyList<LotAllocation>> AllocateAsync(
        PickOrderLine detail, int warehouseId, IReadOnlyList<PickingScan> scans, CancellationToken ct)
    {
        var lineScans = scans.Where(s => s.IssueRequestDetailId == detail.Id).ToList();
        var stock     = await _inventory.GetLotStockForUpdateAsync(detail.MaterialId, warehouseId, ct);

        // Phần lẻ bóc từ một kiện đã biết lô của nó, nên đi cùng đường với kiện
        // nguyên: chỉ phần lẻ không gắn kiện nào mới cần FIFO quyết hộ.
        var fromPackages = lineScans
            .Where(s => s.LotId is not null)
            .GroupBy(s => s.LotId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));

        var looseQuantity = lineScans
            .Where(s => s.ScanType == PickingScanTypes.Loose && s.LotId is null)
            .Sum(s => s.Quantity);

        var allocations = fromPackages
            .Select(kv => new LotAllocation(
                kv.Key,
                stock.FirstOrDefault(l => l.LotId == kv.Key).LotNumber ?? $"#{kv.Key}",
                kv.Value,
                stock.FirstOrDefault(l => l.LotId == kv.Key).UnitCost))
            .ToList();

        if (looseQuantity > 0)
        {
            var remainingStock = stock
                .Select(l => l with
                {
                    AvailableQuantity = l.AvailableQuantity - fromPackages.GetValueOrDefault(l.LotId, 0),
                })
                .ToList();

            try
            {
                allocations.AddRange(FifoAllocator.Allocate(remainingStock, looseQuantity));
            }
            catch (InsufficientStockException ex)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.InsufficientStock,
                        $"Available stock of {detail.MaterialCode} is insufficient for loose picking. {ex.Message}")
                    .With("materialCode", detail.MaterialCode)
                    .With("required", ex.Required)
                    .With("available", ex.Available);
            }
        }

        // Gộp theo lô: kiện và phần lẻ có thể rơi vào cùng một lô, và sổ cái nên
        // có một dòng cho mỗi lô chứ không phải hai dòng cùng lô cạnh nhau.
        return [.. allocations
            .GroupBy(a => a.LotId)
            .Select(g => new LotAllocation(
                g.Key, g.First().LotNumber, g.Sum(a => a.Quantity), g.First().UnitCost))];
    }

    /// <summary>
    /// Ai được bấm hoàn tất: người đang giữ phiên. Đóng thiếu hàng thì GPS và
    /// Admin cũng được, kể cả khi phiên đang ở tay người khác (OQ-12) — nếu
    /// không thì một tablet bỏ quên sẽ khóa yêu cầu đó lại mãi.
    /// </summary>
    private async Task<PickingSession> RequireCompleterSessionAsync(
        PickOrder request, bool closeShort, CancellationToken ct)
    {
        var session = await _picking.GetActiveSessionAsync(request.Id, ct)
                      ?? throw new BusinessRuleException(
                          WarehouseErrors.NoActiveClaim,
                          "No active picking session exists for this request.");

        if (session.ClaimedByUserId == _currentUser.UserId)
        {
            return session;
        }

        // Đóng thiếu hộ phiên của người khác cũng là một kiểu cưỡng chế, nên
        // dùng chung đúng một quyền với force-release.
        if (closeShort && await _guard.CanForceReleaseAsync(ct))
        {
            return session;
        }

        throw new ForbiddenException(
                WarehouseErrors.NotClaimOwner,
                $"This request is currently being picked by {session.ClaimedByFullName ?? session.ClaimedByUserName}.")
            .With("claimedByFullName", session.ClaimedByFullName);
    }

    private async Task MarkScannedPackagesIssuedAsync(
        IReadOnlyList<PickingScan> scans, DateTime now, CancellationToken ct)
    {
        // Kiện bị bóc để lấy lẻ: trừ đúng phần đã lấy thay vì xuất cả kiện. Gộp
        // theo kiện vì một yêu cầu có thể bóc cùng một kiện nhiều lần.
        var openedAmounts = scans
            .Where(s => s.ScanType == PickingScanTypes.Loose && s.PackageId is not null)
            .GroupBy(s => s.PackageId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));

        foreach (var (packageId, amount) in openedAmounts)
        {
            var package = await _packages.GetByIdAsync(packageId, ct);

            if (package is null || !PackageStatuses.IsPickable(package.Status)
                || await _packages.ReduceQuantityAsync(packageId, package.Quantity, amount, now, ct) == 0)
            {
                throw new ConflictException(
                        WarehouseErrors.PackageNotAvailable,
                        $"Package {package?.PackageNumber ?? $"#{packageId}"} changed after scanning; "
                        + "unable to deduct loose quantity.")
                    .With("packageNumber", package?.PackageNumber);
            }
        }

        foreach (var scan in scans.Where(s =>
                     s.ScanType == PickingScanTypes.Package && s.PackageId is not null))
        {
            // Kèm số lượng đã quét: trạng thái không đổi khi kiện bị TÁCH, nên
            // chỉ so trạng thái thì một kiện quét 10 rồi bị chuyến chuyển kho
            // bớt còn 5 vẫn xuất trót lọt, và sổ ghi xuất 10.
            var affected = await _packages.ChangeStatusAsync(
                scan.PackageId!.Value, PackageStatuses.Available, PackageStatuses.Issued, now,
                scan.Quantity, ct);

            if (affected == 0)
            {
                // Kiện đã đổi sau lúc quét: hỏng, bị chuyển kho, hoặc bị tách
                // bớt. Dừng cả giao dịch — xuất một kiện không còn như thế là
                // nói dối.
                throw new ConflictException(
                        WarehouseErrors.PackageNotAvailable,
                        $"Package {scan.PackageNumber} is no longer available with the quantity "
                        + $"that was scanned ({scan.Quantity:N0}).")
                    .With("packageNumber", scan.PackageNumber)
                    .With("scannedQuantity", scan.Quantity);
            }
        }
    }
}
