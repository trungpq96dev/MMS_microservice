namespace MMS.Warehouse.Features.Receiving;

/// <summary>
/// Nghiệp vụ Yêu cầu nhập kho (Inbound Requests) đối xứng với Yêu cầu xuất:
///   Draft -> Submitted -> Sent (QR Expected + email) -> PartiallyReceived -> Completed (sơ đồ v2.2 §6)
///   Không có bước duyệt Leader/GPS: phiếu nhập đi đúng vòng đời PO.
///   (tạo lô FIFO, cộng tồn kho &amp; giá bình quân, ghi sổ cái GoodsReceipt, sinh QR kiện Available).
/// </summary>
public sealed class InboundReceivingService
{
    private static readonly string[] GpsVisibleStatuses =
    [
        ReceivingOrderStatuses.Sent,
        ReceivingOrderStatuses.PartiallyReceived,
        ReceivingOrderStatuses.Completed,
    ];

    private static readonly string[] WarehouseVisibleStatuses =
    [
        ReceivingOrderStatuses.Sent,
        ReceivingOrderStatuses.PartiallyReceived,
        ReceivingOrderStatuses.Completed,
    ];

    private readonly IInboundOrderRepository    _repo;
    private readonly IReceivingDiscrepancyRepository  _exceptions;
    private readonly IShortageReasonRepository     _catalog;
    private readonly InventoryService             _inventory;
    private readonly IOutbox               _outbox;
    private readonly IUnitOfWork                  _uow;
    private readonly ICurrentUser                 _currentUser;
    private readonly IAuditService                _audit;
    private readonly IDateTimeProvider            _clock;

    public InboundReceivingService(
        IInboundOrderRepository repo,
        IReceivingDiscrepancyRepository exceptions,
        IShortageReasonRepository catalog,
        InventoryService inventory,
        IOutbox outbox,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock)
    {
        _repo        = repo;
        _exceptions  = exceptions;
        _catalog     = catalog;
        _inventory   = inventory;
        _outbox      = outbox;
        _uow         = uow;
        _currentUser = currentUser;
        _audit       = audit;
        _clock       = clock;
    }

    // ------------------------------------------------------------------ đọc --

    public async Task<IReadOnlyList<PackageDto>> GetPackagesAsync(int id, CancellationToken ct = default)
    {
        // Phiếu chưa gửi NCC thì chưa sang kho, nên chưa có kiện nào.
        if (await _repo.GetByIdAsync(id, ct) is not { } req)
        {
            return [];
        }

        await EnsureCanReadAsync(req, ct);
        return await _repo.GetPackagesAsync(req.RequestNumber, ct);
    }

    // ------------------------------------------------------------- tạo / sửa --

    // --------------------------------------------------------------- duyệt --

    // --------------------------------------------------- kho xác nhận nhập --

    /// <summary>
    /// Kho xác nhận nhận hàng (nhận nhiều đợt: Sent -> PartiallyReceived -> Completed):
    /// tạo lô FIFO, cộng tồn kho &amp; giá bình quân, ghi sổ cái GoodsReceipt,
    /// chuyển kiện QR Expected -> Available (hoặc sinh mới nếu chưa có).
    /// </summary>
    public Task<InboundOrderDetailDto> ConfirmReceiveAsync(
        int id, ConfirmInboundReceiveInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            // Khóa phiếu TRƯỚC khi đọc. Với READ_COMMITTED_SNAPSHOT câu SELECT
            // không chờ ai, nên hai người cùng bấm nhận hàng sẽ cùng đọc số đã
            // nhận cũ rồi cùng cộng thêm — dòng kết thúc với số nhận vượt số
            // yêu cầu.
            await _repo.LockAsync(id, innerCt);

            var req = await _repo.GetByIdAsync(id, innerCt)
                      ?? throw new NotFoundException("Inbound request not found.");

            // Nhận xong rồi mà nhận tiếp là xung đột (409), kiểm trước khi xét trạng thái
            // vì phiếu đã nhận đủ cũng không còn ở Sent / PartiallyReceived.
            if (req.ReceivingStatus == "Completed")
            {
                throw new ConflictException(
                    WarehouseErrors.AlreadyIssued, "Receiving has already been completed for this inbound request.");
            }

            if (req.ApprovalStatus is not (ReceivingOrderStatuses.Sent or ReceivingOrderStatuses.PartiallyReceived))
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    "Only requests sent to supplier (Sent / PartiallyReceived) can be confirmed for receiving.");
            }

            var targetBinId = input.BinId ?? req.BinId;
            if (targetBinId is not null)
            {
                await EnsureWarehouseAsync(req.WarehouseId, targetBinId, innerCt);
            }

            var now         = _clock.UtcNow;
            var receiptDate = input.ReceiptDate ?? DateOnly.FromDateTime(now);
            var hasOverrides = input.Lines is { Count: > 0 };
            var overrides    = (input.Lines ?? []).ToDictionary(x => x.DetailId, x => x);
            var pkgSeq       = (await _repo.GetPackagesAsync(req.RequestNumber, innerCt)).Count;
            var anyProcessed = false;
            var allLinesDone = true;
            var shortLines   = new List<string>();

            // Đóng phiếu dù thiếu: mọi dòng còn thiếu phải có lý do. Kiểm hết
            // một lượt trước khi cộng tồn, để không có chuyện nửa phiếu đã vào
            // kho rồi mới báo lỗi.
            if (input.CloseShort)
            {
                var missingReason = new List<string>();

                foreach (var line in req.Lines)
                {
                    var processed = line.ReceivedQuantity + line.RejectedQuantity + line.DamagedQuantity;
                    var hasOv     = overrides.TryGetValue(line.Id, out var ovLine);
                    var batch     = hasOverrides
                        ? (hasOv ? ovLine!.ReceivedQuantity + ovLine.RejectedQuantity + ovLine.DamagedQuantity : 0m)
                        : Math.Max(0m, line.RequestedQuantity - processed);

                    if (processed + batch >= line.RequestedQuantity)
                    {
                        continue;
                    }

                    var reasonId = (hasOv ? ovLine!.ShortageReasonId : null) ?? line.ShortageReasonId;

                    if (reasonId is null)
                    {
                        missingReason.Add(line.MaterialCode);
                        continue;
                    }

                    await EnsureReceivingReasonAsync(reasonId.Value, innerCt);
                    await _repo.SetLineShortageReasonAsync(line.Id, reasonId, innerCt);
                }

                if (missingReason.Count > 0)
                {
                    throw new BusinessRuleException(
                            ErrorCodes.ReasonRequired,
                            "Every line still short needs a shortage reason before the inbound request can be closed.")
                        .With("linesMissingReason", missingReason);
                }
            }

            foreach (var line in req.Lines)
            {
                var alreadyProcessed = line.ReceivedQuantity + line.RejectedQuantity + line.DamagedQuantity;
                var remaining        = Math.Max(0m, line.RequestedQuantity - alreadyProcessed);

                var hasOverride = overrides.TryGetValue(line.Id, out var ov);
                var qty         = hasOverrides ? (hasOverride ? ov!.ReceivedQuantity : 0m) : remaining;
                var rejectedQty = hasOverride ? ov!.RejectedQuantity : 0m;
                var damagedQty  = hasOverride ? ov!.DamagedQuantity  : 0m;

                if (qty < 0 || rejectedQty < 0 || damagedQty < 0)
                {
                    throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Received, damaged, and rejected quantities cannot be negative.");
                }

                var batchProcessed = qty + rejectedQty + damagedQty;
                if (batchProcessed == 0)
                {
                    if (remaining > 0)
                    {
                        allLinesDone = false;

                        if (input.CloseShort)
                        {
                            await RecordShortageAsync(req, line, qty: 0m, remaining, ov, now, innerCt);
                            shortLines.Add(line.MaterialCode ?? string.Empty);
                        }
                    }

                    continue;
                }

                anyProcessed = true;

                // Chặn nhận lũy kế vượt số lượng đặt.
                if (batchProcessed > remaining)
                {
                    throw new BusinessRuleException(
                            WarehouseErrors.ExceedsRequested,
                            $"{line.MaterialCode}: cumulative accepted + damaged/rejected quantity ({alreadyProcessed + batchProcessed:N0}) exceeds requested quantity ({line.RequestedQuantity:N0}).")
                        .With("materialCode", line.MaterialCode)
                        .With("requestedQuantity", line.RequestedQuantity);
                }

                if (batchProcessed < remaining)
                {
                    allLinesDone = false;
                }

                var lineWhId  = line.WarehouseId > 0 ? line.WarehouseId : req.WarehouseId;
                var lineBinId = input.BinId ?? line.BinId ?? req.BinId;
                int? lotId    = null;

                // Chỉ cộng AcceptedQuantity (qty) vào tồn kho khả dụng; hàng hỏng/từ chối KHÔNG cộng tồn!
                if (qty > 0)
                {
                    var lotNumber = alreadyProcessed == 0
                        ? $"LOT-{req.RequestNumber}-{line.LineNumber:D2}"
                        : $"LOT-{req.RequestNumber}-{line.LineNumber:D2}-{now:HHmmss}";

                    var (lot, _) = await _inventory.ReceiveAsync(
                        line.MaterialId,
                        lineWhId,
                        lineBinId,
                        lotNumber,
                        receiptDate,
                        qty,
                        line.UnitCost,
                        referenceType: "InboundRequest",
                        referenceId: req.Id,
                        referenceNo: req.RequestNumber,
                        note: TrimOrNull(input.Notes) ?? $"{InboundRequestTypes.Label(req.InboundType)}: {req.Purpose}",
                        ct: innerCt,
                        transactionType: InventoryTransactionTypes.GoodsReceipt);

                    lotId = lot.Id;

                    if (line.PackingRequired)
                    {
                        // Chuyển kiện QR Expected đã sinh ở bước Sent -> Available; chỉ sinh mới phần chưa có Expected.
                        var activatedQty = await _repo.ActivateExpectedPackagesAsync(
                            req.RequestNumber, line.MaterialId, lot.Id, qty, now, innerCt);

                        var leftoverQty = qty - activatedQty;
                        if (leftoverQty > 0)
                        {
                            foreach (var packQty in PackageSplitter.Split(leftoverQty, line.MasterMaterialSize))
                            {
                                pkgSeq++;
                                var pkgNumber = $"{req.RequestNumber}-{pkgSeq:D2}";
                                await _repo.InsertAvailablePackageAsync(
                                    pkgNumber, line.MaterialId, lineWhId, lineBinId,
                                    lot.Id, packQty, now, innerCt);
                            }
                        }
                    }
                }

                var marked = await _repo.MarkLineReceivedAsync(
                    line.Id, qty, lotId, rejectedQty, damagedQty, innerCt);

                if (marked == 0)
                {
                    // Trần nằm trong câu UPDATE: 0 dòng nghĩa là tổng sẽ vượt
                    // số yêu cầu, thường vì có người vừa nhận phần này xong.
                    throw new ConflictException(
                            ErrorCodes.ConcurrencyConflict,
                            $"{line.MaterialCode}: the quantity received was just updated by another "
                            + "user and this entry would exceed the requested amount. Please reload.")
                        .With("materialCode", line.MaterialCode);
                }

                if (input.CloseShort && batchProcessed < remaining)
                {
                    await RecordShortageAsync(
                        req, line, qty, remaining - batchProcessed, ov, now, innerCt);
                    shortLines.Add(line.MaterialCode ?? string.Empty);
                }

                // Ghi nhận sai lệch / hàng hỏng vào ReceivingDiscrepancies nếu có hàng lỗi/từ chối.
                if (rejectedQty > 0 || damagedQty > 0)
                {
                    var reason = TrimOrNull(ov?.DiscrepancyReason)
                                 ?? TrimOrNull(input.Notes)
                                 ?? $"Discrepancy while receiving {req.RequestNumber} (Accepted: {qty:N0}, Rejected: {rejectedQty:N0}, Damaged: {damagedQty:N0})";

                    await _exceptions.InsertDiscrepancyAsync(
                        ReceivingDiscrepancyService.SourceInboundRequest,
                        req.Id, req.RequestNumber, line.Id,
                        line.MaterialId, lineWhId, packageId: null,
                        line.RequestedQuantity, qty, rejectedQty, damagedQty,
                        reason, _currentUser.UserId!.Value, _currentUser.DeviceId, now, innerCt);
                }
            }

            // Đợt này không nhận gì thì bình thường là thao tác thừa — trừ khi
            // đang đóng thiếu một phiếu đã nhận dở. Yêu cầu 100, nhận 60, nhà
            // cung cấp báo không giao nốt: đợt cuối đúng là 0, và chặn ở đây
            // làm phiếu treo mãi ở PartiallyReceived. ReceivingService đã cho
            // phép đúng tình huống ấy từ lâu.
            var receivedEarlier = req.Lines.Any(l =>
                l.ReceivedQuantity + l.RejectedQuantity + l.DamagedQuantity > 0);

            if (!anyProcessed && !(input.CloseShort && receivedEarlier))
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Please enter at least one received, damaged, or rejected quantity greater than 0.");
            }

            // Đủ 100% -> Completed, còn thiếu -> PartiallyReceived để mở nhận đợt
            // tiếp. Đóng thiếu có lý do cũng là Completed: phiếu khép lại, phần
            // hụt đã nằm ở ReceivingDiscrepancies chứ không chờ nữa.
            var newReceivingStatus = allLinesDone || input.CloseShort
                ? "Completed"
                : ReceivingOrderStatuses.PartiallyReceived;
            var affected = await _repo.UpdateReceivingProgressAsync(req.Id, newReceivingStatus, _currentUser.UserId!.Value, now, innerCt);
            if (affected == 0)
            {
                throw new ConflictException(WarehouseErrors.AlreadyIssued, "Receiving was just confirmed by another user.");
            }

            await _audit.LogAsync(
                AuditActions.ConfirmReceiving, AuditEntityTypes.InboundRequest, req.Id,
                newValue: new { req.RequestNumber, newReceivingStatus, closedShort = input.CloseShort, shortLines },
                description: input.CloseShort && shortLines.Count > 0
                    ? $"Confirmed receiving for inbound request {req.RequestNumber} and closed it short "
                      + $"({shortLines.Count} line(s): {string.Join(", ", shortLines)})"
                    : $"Confirmed receiving for inbound request {req.RequestNumber} ({newReceivingStatus})",
                cancellationToken: innerCt);

            var received = (await _repo.GetByIdAsync(req.Id, innerCt))!;

            await _outbox.EnqueueAsync(new InboundRequestReceived(
                req.Id, newReceivingStatus, now,
                [.. received.Lines.Select(l => new InboundRequestLineReceived(
                    l.Id, l.ReceivedQuantity, l.RejectedQuantity, l.DamagedQuantity, l.LotId, l.LotNumber, l.ShortageReasonId))],
                new EventActor(_currentUser.UserId, _currentUser.UserName)), innerCt);

            return received;
        }, cancellationToken: ct);

    /// <summary>
    /// Ghi phần hụt của một dòng vào ReceivingDiscrepancies khi đóng phiếu thiếu.
    /// Hàng đã đặt mà không về thì phải còn dấu vết, không im lặng biến mất.
    /// </summary>
    private async Task RecordShortageAsync(
        InboundOrderDetailDto req, InboundOrderLineDto line,
        decimal qty, decimal missing,
        ConfirmInboundReceiveLineInput? ov, DateTime now, CancellationToken ct)
    {
        var reasonId = ov?.ShortageReasonId ?? line.ShortageReasonId;
        var reason   = reasonId is int id
            ? (await _catalog.GetShortageReasonByIdAsync(id, ct))?.NameEn
            : null;

        await _exceptions.InsertDiscrepancyAsync(
            ReceivingDiscrepancyService.SourceInboundRequest,
            req.Id, req.RequestNumber, line.Id,
            line.MaterialId,
            line.WarehouseId > 0 ? line.WarehouseId : req.WarehouseId,
            packageId: null,
            line.RequestedQuantity, line.ReceivedQuantity + qty, missing, damagedQuantity: 0,
            reason ?? TrimOrNull(ov?.DiscrepancyReason) ?? "Short on arrival",
            _currentUser.UserId!.Value, _currentUser.DeviceId, now, ct);
    }

    /// <summary>Lý do phải còn dùng được và phải thuộc phạm vi nhận hàng.</summary>
    private async Task EnsureReceivingReasonAsync(int reasonId, CancellationToken ct)
    {
        var reason = await _catalog.GetShortageReasonByIdAsync(reasonId, ct)
                     ?? throw new NotFoundException(AuditEntityTypes.ShortageReason, reasonId);

        if (!reason.IsActive)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, $"Shortage reason {reason.Code} is no longer in use.");
        }

        if (reason.Scope is not (ShortageReasonScopes.Receiving or ShortageReasonScopes.Both))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, $"Shortage reason {reason.Code} does not apply to receiving.");
        }
    }

    // ------------------------------------------------------------- phạm vi --

    private async Task EnsureCanReadAsync(InboundOrderDetailDto req, CancellationToken ct)
    {
        if (_currentUser.IsInRole(RoleCodes.Admin))
        {
            return;
        }

        // Người tạo luôn xem được chính phiếu của mình.
        if (req.RequesterUserId == _currentUser.UserId)
        {
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Accounting) || _currentUser.IsInRole(RoleCodes.Pm))
        {
            if (req.ApprovalStatus == InboundOrderStatuses.Draft)
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "You do not have permission to view another user's draft.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Gps))
        {
            if (!GpsVisibleStatuses.Contains(req.ApprovalStatus))
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "GPS can only view inbound requests that have been sent to the supplier.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Leader))
        {
            var departmentId = await _uow.QueryFirstOrDefaultAsync<int?>(
                "SELECT DepartmentId FROM dbo.UserReplicas WHERE Id = @UserId;", new { _currentUser.UserId }, ct);
            if (departmentId != req.DepartmentId)
            {
                throw new ForbiddenException(WarehouseErrors.DepartmentMismatch, "This request belongs to another department.");
            }
            if (req.ApprovalStatus == InboundOrderStatuses.Draft)
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "You do not have permission to view unsubmitted drafts.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.WarehouseStaff))
        {
            if (!WarehouseVisibleStatuses.Contains(req.ApprovalStatus))
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "Warehouse staff can only view requests sent to suppliers.");
            }
            return;
        }

        throw new ForbiddenException(WarehouseErrors.NotRequestOwner, "You can only view inbound requests that you created.");
    }

    private async Task EnsureWarehouseAsync(int warehouseId, int? binId, CancellationToken ct)
    {
        if (await _uow.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.BinReplicas WHERE Id = @binId AND WarehouseId = @warehouseId;",
                new { binId, warehouseId }, ct) == 0)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Selected bin does not belong to the chosen warehouse.");
        }
    }

    private static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
