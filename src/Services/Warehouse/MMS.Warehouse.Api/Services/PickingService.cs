using Microsoft.Extensions.Logging;

namespace MMS.Warehousing;

/// <summary>
/// Lấy hàng trên tablet (spec 7).
///
/// Ba điều phải đúng, và cả ba đều được bảo vệ ở database chứ không chỉ ở đây:
///   1. Một yêu cầu chỉ một người lấy  → chỉ mục duy nhất có lọc trên PickingSessions.
///   2. Một kiện chỉ xuất một lần      → chỉ mục duy nhất có lọc trên PickingScans.
///   3. Một yêu cầu chỉ xuất kho một lần → UNIQUE trên IssueTransactions.IssueRequestId.
///
/// Giao diện ẩn nút là chuyện lịch sự với người dùng; ba chỉ mục trên mới là
/// thứ giữ cho kho không bị xuất trùng (spec 2.2, 7.3).
/// </summary>
public sealed class PickingService
{
    private readonly IPickingRepository          _picking;
    private readonly IQualityExceptionRepository _exceptions;
    private readonly IPackageRepository          _packages;
    private readonly IPickOrderRepository  _requests;
    private readonly InventoryService         _inventory;
    private readonly LowStockDetector         _lowStock;
    private readonly PickingOptions        _options;
    private readonly IShortageReasonRepository _catalog;
    private readonly IOutbox           _outbox;
    private readonly IUnitOfWork              _uow;
    private readonly ICurrentUser             _currentUser;
    private readonly IAuditService            _audit;
    private readonly IDateTimeProvider        _clock;
    private readonly IPickingNotifier         _notifier;
    private readonly ILogger<PickingService>  _logger;
    private readonly PickOrderAccessPolicy _access;
    private readonly IPermissionChecker _permissions;

    public PickingService(
        IPickingRepository picking,
        IQualityExceptionRepository exceptions,
        IPackageRepository packages,
        IPickOrderRepository requests,
        InventoryService inventory,
        LowStockDetector lowStock,
        Microsoft.Extensions.Options.IOptions<PickingOptions> options,
        IShortageReasonRepository catalog,
        IOutbox outbox,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock,
        IPickingNotifier notifier,
        ILogger<PickingService> logger,
        PickOrderAccessPolicy access,
        IPermissionChecker permissions)
    {
        _access      = access;
        _permissions = permissions;
        _picking     = picking;
        _exceptions  = exceptions;
        _packages    = packages;
        _requests    = requests;
        _inventory   = inventory;
        _lowStock    = lowStock;
        _options     = options.Value;
        _catalog     = catalog;
        _outbox      = outbox;
        _uow         = uow;
        _currentUser = currentUser;
        _audit       = audit;
        _clock       = clock;
        _notifier    = notifier;
        _logger      = logger;
    }

    /// <summary>
    /// Chạy thao tác đổi bảng rồi báo cho các màn hình đang mở phiếu đó. Gọi
    /// SAU khi transaction đã commit: báo sớm hơn thì client đọc lại còn thấy
    /// dữ liệu cũ. Kênh đẩy hỏng không được làm hỏng thao tác đã ghi xong.
    /// </summary>
    private async Task<PickingBoardDto> NotifyAsync(Task<PickingBoardDto> work, CancellationToken ct)
    {
        var board = await work;

        try
        {
            await _notifier.BoardChangedAsync(board.IssueRequestId, board.RequestNumber, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Không đẩy được thông báo bảng picking {RequestNumber}.", board.RequestNumber);
        }

        return board;
    }

    // ------------------------------------------------------------------ đọc --

    /// <summary>
    /// Quét Request QR (spec 7.2 bước 3-4). Chỉ tra cứu và kiểm tra, chưa giữ
    /// chỗ: người quét có quyền nhìn thấy mình đang đứng trước yêu cầu nào và ai
    /// đang giữ nó, trước khi quyết định bấm nhận.
    /// </summary>
    public async Task<PickingBoardDto> ResolveByNumberAsync(
        string requestNumber, CancellationToken ct = default)
    {
        var request = await _requests.GetByNumberAsync(requestNumber.Trim(), ct)
                      ?? throw new NotFoundException($"No issue request found with number {requestNumber}.");

        return await BuildBoardAsync(request, ct);
    }

    public async Task<PickingBoardDto> GetBoardAsync(int requestId, CancellationToken ct = default)
    {
        var request = await _requests.GetByIdAsync(requestId, ct)
                      ?? throw new NotFoundException("Issue request not found.");

        // Quyền IssueRequests.View mở được màn hình, không mở được từng phiếu.
        // Thiếu dòng này thì vào thẳng /api/picking/{id} là đọc được bảng lấy
        // hàng của phòng khác: vật tư, số lượng, lý do xin (C20).
        await _access.EnsureCanReadAsync(request, ct);

        return await BuildBoardAsync(request, ct);
    }

    /// <summary>
    /// Hàng chờ lấy hàng cho màn Picking (PC): phiếu đã GPS duyệt mà chưa xuất
    /// xong, kèm tiến độ và người đang giữ. Danh sách yêu cầu xuất dùng chung
    /// không nói được hai thứ đó, nên người ở bàn phải mở từng phiếu mới biết
    /// phiếu nào còn việc.
    /// </summary>
    public async Task<IReadOnlyList<PickingQueueItemDto>> GetQueueAsync(
        int top = 200, CancellationToken ct = default)
    {
        var me    = _currentUser.UserId;
        var items = await _picking.GetQueueAsync(top, ct);

        return items.Select(item => new PickingQueueItemDto(
            item.Id,
            item.RequestNumber,
            item.RequesterFullName,
            item.DepartmentCode,
            item.DepartmentName,
            item.WarehouseCode,
            item.RequestDate,
            item.Purpose,
            item.FulfillmentStatus,
            item.LineCount,
            item.TotalRequested,
            item.TotalScanned,
            item.TotalRequested <= 0
                ? 0
                : Math.Round(item.TotalScanned * 100m / item.TotalRequested, 1),
            item.ShortLineCount,
            item.SettledShortLineCount,
            item.ClaimedByUserId,
            item.ClaimedByFullName,
            item.SessionExpiresAt,
            item.ClaimedByUserId is not null && item.ClaimedByUserId == me)).ToList();
    }

    /// <summary>Danh sách phẳng các dòng vật tư cho màn Picking (PC): Pending (chưa xuất) hoặc Issued (đã xuất).</summary>
    public async Task<IReadOnlyList<PickingDesktopLineDto>> GetDesktopLinesAsync(
        string mode = "Pending", int top = 500, CancellationToken ct = default)
    {
        var isIssuedMode = string.Equals(mode?.Trim(), "Issued", StringComparison.OrdinalIgnoreCase);
        var me   = _currentUser.UserId;
        var now  = _clock.UtcNow;
        var rows = await _picking.GetDesktopLinesAsync(isIssuedMode ? "Issued" : "Pending", top, ct);

        var byRequest = rows
            .GroupBy(r => r.IssueRequestId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var result = new List<PickingDesktopLineDto>(rows.Count);
        foreach (var r in rows)
        {
            var isClaimed  = !isIssuedMode && r.ClaimedByUserId is not null && r.SessionExpiresAt is { } exp && exp > now;
            var isMine     = isClaimed && r.ClaimedByUserId == me;
            var isComplete = r.ScannedQuantity >= r.RequestedQuantity;
            var isSettled  = isComplete || r.ShortageReasonId is not null;

            var reqLines = byRequest[r.IssueRequestId];
            var allComplete = reqLines.All(x => x.ScannedQuantity >= x.RequestedQuantity);
            var anyPicked   = reqLines.Any(x => x.ScannedQuantity > 0);
            var allSettled  = reqLines.All(x => x.ScannedQuantity >= x.RequestedQuantity || x.ShortageReasonId is not null);

            var canComplete   = isMine && reqLines.Count > 0 && allComplete;
            var canCloseShort = isMine && !allComplete && anyPicked && allSettled;

            result.Add(new PickingDesktopLineDto(
                r.IssueRequestId,
                r.RequestNumber,
                r.DepartmentCode,
                r.DepartmentName,
                r.RequesterFullName,
                r.WarehouseCode,
                r.RequestDate,
                DateOnly.FromDateTime(r.PlanIssueDate),
                r.FulfillmentStatus,
                r.IssueRequestDetailId,
                r.LineNumber,
                r.MaterialId,
                r.MaterialCode,
                r.MaterialName,
                r.UomCode,
                r.PackingRequired,
                r.MasterMaterialSize,
                r.AvailableStock,
                r.RequestedQuantity,
                r.ScannedQuantity,
                r.ShortageReasonId,
                r.ShortageReasonCode,
                r.ShortageReasonName,
                isClaimed ? r.ClaimedByUserId : null,
                isIssuedMode ? r.ClaimedByFullName : (isClaimed ? r.ClaimedByFullName : null),
                isClaimed ? r.SessionClaimedAt : null,
                isClaimed ? r.SessionExpiresAt : null,
                r.PickingDateTime,
                r.TransactionNumber,
                isClaimed,
                isMine,
                isComplete,
                isSettled,
                CanEdit: isMine,
                CanCompleteRequest: canComplete,
                CanCloseShortRequest: canCloseShort));
        }

        return result;
    }

    // ----------------------------------------------------------- giữ chỗ --

    /// <summary>Nhận yêu cầu về mình để lấy hàng (spec 7.2 bước 5).</summary>
    public Task<PickingBoardDto> ClaimAsync(string requestNumber, CancellationToken ct = default) =>
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByNumberAsync(requestNumber.Trim(), innerCt)
                          ?? throw new NotFoundException($"No issue request found with number {requestNumber}.");

            EnsurePickable(request);

            var now      = _clock.UtcNow;
            var existing = await _picking.GetActiveSessionAsync(request.Id, innerCt);

            if (existing is not null)
            {
                // Chính mình đang giữ: bấm lại trên tablet khác hoặc sau khi mất
                // mạng không được coi là lỗi.
                if (existing.ClaimedByUserId == _currentUser.UserId)
                {
                    return await BuildBoardAsync(request, innerCt);
                }

                if (existing.ExpiresAt > now)
                {
                    throw new ConflictException(
                            ErrorCodes.PickingAlreadyClaimed,
                            $"This request is currently being picked by {existing.ClaimedByFullName ?? existing.ClaimedByUserName}.")
                        .With("claimedByUserName", existing.ClaimedByUserName)
                        .With("claimedByFullName", existing.ClaimedByFullName)
                        .With("expiresAt", existing.ExpiresAt);
                }

                // Hết hạn mà job nền chưa kịp chạy: thu hồi ngay tại đây thay vì
                // bắt người đứng ở kho chờ đến lượt quét của job.
                await _picking.ReleaseSessionAsync(
                    existing.Id, PickingReleaseTypes.AutoReleased, null,
                    "Expired; auto-released when claimed by another operator", now, innerCt);

                await AuditSessionAsync(AuditActions.PickingAutoRelease, existing, request,
                    "Claim expired; auto-released", innerCt);
            }

            var timeout = ClaimTimeout;
            var session = new PickingSession
            {
                IssueRequestId  = request.Id,
                ClaimedByUserId = _currentUser.UserId!.Value,
                ClaimedAt       = now,
                ExpiresAt       = now.Add(timeout),
                DeviceId        = _currentUser.DeviceId,
                CreatedAt       = now,
            };

            try
            {
                session.Id = await _picking.InsertSessionAsync(session, innerCt);
            }
            catch (DuplicateClaimException)
            {
                // Hai tablet bấm nhận trong cùng một khoảnh khắc: chỉ mục duy
                // nhất của database vừa quyết định ai thắng (spec 7.3).
                var winner = await _picking.GetActiveSessionAsync(request.Id, innerCt);

                throw new ConflictException(
                        ErrorCodes.PickingAlreadyClaimed,
                        $"This request was just claimed by {winner?.ClaimedByFullName ?? "another user"}.")
                    .With("claimedByUserName", winner?.ClaimedByUserName);
            }

            // Bắt đầu lấy hàng thì chuyển trạng thái fulfillment; nhận lại một
            // yêu cầu đang dở (PartiallyIssued) thì giữ nguyên trạng thái đó.
            if (request.FulfillmentStatus == FulfillmentStatuses.NotStarted)
            {
                await _requests.ChangeFulfillmentStatusAsync(
                    request.Id, FulfillmentStatuses.NotStarted, FulfillmentStatuses.Picking,
                    null, null, null, now, innerCt);
            }

            await AuditSessionAsync(AuditActions.PickingClaim, session, request,
                $"Claimed picking for request {request.RequestNumber}", innerCt);

            var refreshed = await _requests.GetByIdAsync(request.Id, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>Người đang giữ tự thả, hoặc GPS/Admin cưỡng chế (OQ-06).</summary>
    public Task<PickingBoardDto> ReleaseAsync(
        int requestId, string? reason, bool force, CancellationToken ct = default) =>
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            var session = await _picking.GetActiveSessionAsync(requestId, innerCt)
                          ?? throw new BusinessRuleException(
                              ErrorCodes.NoActiveClaim, "No one is currently picking this request.");

            if (force)
            {
                // Hỏi quyền, không hỏi tên role. Gắn cứng "GPS hoặc Admin" làm
                // mọi chỉnh sửa phân quyền ở System -> Roles thành vô nghĩa:
                // Admin cấp Picking.ForceRelease cho tổ trưởng kho, nút hiện
                // lên, bấm vào thì 403 (OQ-06, E36).
                if (!await CanForceReleaseAsync(innerCt))
                {
                    throw new ForbiddenException(
                        ErrorCodes.Forbidden,
                        "You do not have permission to force-release a picking session.");
                }

                // Cưỡng chế lấy yêu cầu khỏi tay người khác là việc phải giải
                // thích được về sau, nên lý do là bắt buộc (OQ-06).
                if (string.IsNullOrWhiteSpace(reason))
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ReasonRequired, "Force-release reason is required.");
                }
            }
            else if (session.ClaimedByUserId != _currentUser.UserId)
            {
                throw new ForbiddenException(
                    ErrorCodes.NotClaimOwner, "Only the current session holder can release this picking session.");
            }

            var now  = _clock.UtcNow;
            var type = force ? PickingReleaseTypes.ForceReleased : PickingReleaseTypes.Released;

            var affected = await _picking.ReleaseSessionAsync(
                session.Id, type, _currentUser.UserId, reason?.Trim(), now, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict, "This picking session was just released by another user.");
            }

            // Thả claim không xóa tiến độ: scan đã được backend xác nhận vẫn
            // giữ nguyên, người sau tiếp tục từ số đã quét (OQ-06).
            var scanned = await GetScannedTotalsAsync(requestId, innerCt);

            if (scanned.Count > 0 && request.FulfillmentStatus == FulfillmentStatuses.Picking)
            {
                await _requests.ChangeFulfillmentStatusAsync(
                    requestId, FulfillmentStatuses.Picking, FulfillmentStatuses.PartiallyIssued,
                    null, null, null, now, innerCt);
            }
            else if (scanned.Count == 0 && request.FulfillmentStatus == FulfillmentStatuses.Picking)
            {
                await _requests.ChangeFulfillmentStatusAsync(
                    requestId, FulfillmentStatuses.Picking, FulfillmentStatuses.NotStarted,
                    null, null, null, now, innerCt);
            }

            await AuditSessionAsync(
                force ? AuditActions.PickingForceRelease : AuditActions.PickingRelease,
                session, request,
                force
                    ? $"Force-released picking session for {request.RequestNumber}: {reason?.Trim()}"
                    : $"Released picking session for {request.RequestNumber}",
                innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    // --------------------------------------------------------------- quét --

    public async Task<IReadOnlyList<PickingExceptionLogDto>> GetExceptionsAsync(
        int requestId, CancellationToken ct = default)
    {
        var request = await _requests.GetByIdAsync(requestId, ct)
                      ?? throw new NotFoundException("Issue request not found.");

        await _access.EnsureCanReadAsync(request, ct);

        return await _exceptions.GetPickingExceptionsByRequestAsync(requestId, ct);
    }

    /// <summary>Quét một kiện (spec 7.2 bước 7-9, kiểm tra theo spec 6.3). Lưu nhật ký ngoại lệ nếu quét lỗi.</summary>
    public async Task<PickingBoardDto> ScanPackageAsync(
        int requestId, ScanPackageRequest input, CancellationToken ct = default)
    {
        try
        {
            return await ScanPackageCoreAsync(requestId, input, ct);
        }
        catch (DomainException ex) when (IsLoggedPickingException(ex.Code))
        {
            // Ghi log ngoại lệ NGOÀI transaction vừa rollback để không bị mất dấu vết!
            try
            {
                var req = await _requests.GetByIdAsync(requestId, ct);
                await _exceptions.InsertPickingExceptionAsync(
                    req?.Id,
                    req?.RequestNumber,
                    input.PackageNumber?.Trim(),
                    ex.Code,
                    ex.Code,
                    ex.Message,
                    _currentUser.UserId,
                    _currentUser.DeviceId,
                    _currentUser.IpAddress,
                    _clock.UtcNow,
                    ct);
            }
            catch (Exception logEx)
            {
                _logger.LogWarning(logEx, "Không ghi được PickingExceptionLogs cho lỗi {Code}.", ex.Code);
            }

            throw;
        }
    }

    private static bool IsLoggedPickingException(string code) => code is
        ErrorCodes.PackageNotFound or
        ErrorCodes.PackageWrongWarehouse or
        ErrorCodes.PackageNotAvailable or
        ErrorCodes.PackageAlreadyScanned or
        ErrorCodes.PackageWrongMaterial or
        ErrorCodes.MaterialNotInRequest or
        ErrorCodes.FifoViolation or
        ErrorCodes.ExceedsRequested;

    private Task<PickingBoardDto> ScanPackageCoreAsync(
        int requestId, ScanPackageRequest input, CancellationToken ct) =>
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            // Gửi lại cùng ScanId thì trả nguyên trạng thái hiện tại. Đây là
            // Gửi lại cùng ScanId là retry do mạng chập chờn hoặc bấm/quét đúp
            // realtime (QĐ-04) — không tạo lần quét thứ hai.
            var replay = await _picking.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await BuildBoardAsync(request, innerCt);
            }

            var session = await RequireMySessionAsync(requestId, innerCt);

            // Giữ khóa phiên NGAY, trước khi đọc tổng đã quét. TouchSession là
            // một UPDATE nên nó giữ khóa dòng tới hết giao dịch, và vì mỗi yêu
            // cầu chỉ có một phiên, hai lần quét song song phải xếp hàng. Chạm
            // phiên sau khi đã đọc tổng thì cả hai cùng đọc một con số cũ rồi
            // cùng ghi — tổng lấy ra vượt số yêu cầu.
            var now = _clock.UtcNow;
            await TouchSessionAsync(session.Id, now, innerCt);

            var package = await _packages.GetByNumberForUpdateAsync(input.PackageNumber.Trim(), innerCt)
                          ?? throw new NotFoundException(
                              ErrorCodes.PackageNotFound,
                              $"No package found with number {input.PackageNumber}.");

            if (package.WarehouseId != request.WarehouseId)
            {
                throw new BusinessRuleException(
                        ErrorCodes.PackageWrongWarehouse,
                        $"Package {package.PackageNumber} belongs to another warehouse and cannot be picked for this request.")
                    .With("packageNumber", package.PackageNumber);
            }

            if (!PackageStatuses.IsPickable(package.Status))
            {
                throw new BusinessRuleException(
                        ErrorCodes.PackageNotAvailable,
                        $"Package {package.PackageNumber} is currently in \"{PackageStatuses.Label(package.Status)}\" status and cannot be issued.")
                    .With("packageStatus", package.Status);
            }

            var alreadyScanned = await _picking.GetActiveScanForPackageAsync(package.Id, innerCt);

            if (alreadyScanned is not null)
            {
                throw new ConflictException(
                        ErrorCodes.PackageAlreadyScanned,
                        $"Package {package.PackageNumber} has already been scanned for this or another request.")
                    .With("packageNumber", package.PackageNumber)
                    .With("scannedForRequestId", alreadyScanned.IssueRequestId);
            }

            var detail = request.Details.FirstOrDefault(d => d.MaterialId == package.MaterialId)
                         ?? throw new BusinessRuleException(
                                 ErrorCodes.MaterialNotInRequest,
                                 $"Material {package.MaterialCode} is not in issue request {request.RequestNumber}.")
                             .With("materialCode", package.MaterialCode);

            var scanned = await GetScannedTotalsAsync(requestId, innerCt);
            var current = scanned.GetValueOrDefault(detail.Id, 0);

            if (current + package.Quantity > detail.RequestedQuantity)
            {
                throw new BusinessRuleException(
                        ErrorCodes.ExceedsRequested,
                        $"Scanning this package exceeds requested quantity: scanned {current:N0}, package {package.Quantity:N0}, "
                        + $"requested {detail.RequestedQuantity:N0}.")
                    .With("scannedQuantity", current)
                    .With("packageQuantity", package.Quantity)
                    .With("requestedQuantity", detail.RequestedQuantity);
            }

            await EnsureFifoAsync(detail, package, requestId, innerCt);

            var scan = new PickingScan
            {
                PickingSessionId     = session.Id,
                IssueRequestId       = requestId,
                IssueRequestDetailId = detail.Id,
                ScanId               = input.ScanId,
                ScanType             = PickingScanTypes.Package,
                PackageId            = package.Id,
                MaterialId           = package.MaterialId,
                LotId                = package.LotId,
                Quantity             = package.Quantity,
                ScannedByUserId      = _currentUser.UserId!.Value,
                DeviceId             = _currentUser.DeviceId,
                ClientScannedAt      = input.ClientScannedAt,
                Note                 = input.Note?.Trim(),
                CreatedAt            = now,
            };

            scan.Id = await _picking.InsertScanAsync(scan, innerCt);

            await _audit.LogAsync(
                AuditActions.PickingScan, AuditEntityTypes.IssueRequest, requestId,
                newValue: new { scan.ScanId, package.PackageNumber, package.Quantity, lot = package.LotNumber },
                description: $"Scanned package {package.PackageNumber} for request {request.RequestNumber}",
                cancellationToken: innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>
    /// Chọn / bỏ chọn lý do thiếu hàng cho một dòng (master dbo.ShortageReasons).
    /// Dòng lấy thiếu nhưng đã có lý do thì được tính là đã xử lý, nhờ vậy phiếu
    /// chốt được mà không phải lấy đủ. Ghi ngay khi người dùng chọn nên màn PC
    /// đang mở cùng phiếu thấy được qua SignalR.
    /// </summary>
    public Task<PickingBoardDto> SetLineShortageReasonAsync(
        int requestId, int detailId, SetLineShortageReasonRequest input, CancellationToken ct = default) =>
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            await RequireMySessionAsync(requestId, innerCt);

            var detail = request.Details.FirstOrDefault(d => d.Id == detailId)
                         ?? throw new BusinessRuleException(
                             ErrorCodes.MaterialNotInRequest,
                             "This material line does not belong to the issue request being picked.");

            ShortageReason? reason = null;

            if (input.ShortageReasonId is int reasonId)
            {
                // Dòng đã lấy đủ thì không có gì để giải thích; chọn lý do lúc
                // này chỉ làm sai số liệu thiếu hụt.
                var scannedTotals = await GetScannedTotalsAsync(requestId, innerCt);

                if (scannedTotals.GetValueOrDefault(detail.Id, 0) >= detail.RequestedQuantity)
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        $"{detail.MaterialCode} has been picked in full; no shortage reason is needed.");
                }

                reason = await _catalog.GetShortageReasonByIdAsync(reasonId, innerCt)
                         ?? throw new NotFoundException(AuditEntityTypes.ShortageReason, reasonId);

                if (!reason.IsActive)
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        $"Shortage reason {reason.Code} is no longer in use.");
                }

                if (reason.Scope is not (ShortageReasonScopes.Picking or ShortageReasonScopes.Both))
                {
                    throw new BusinessRuleException(
                        ErrorCodes.ValidationFailed,
                        $"Shortage reason {reason.Code} does not apply to picking.");
                }
            }

            await _picking.SetLineShortageReasonAsync(detail.Id, input.ShortageReasonId, innerCt);

            await _audit.LogAsync(
                AuditActions.Update, AuditEntityTypes.IssueRequest, requestId,
                newValue: new
                {
                    request.RequestNumber,
                    detail.MaterialCode,
                    shortageReason = reason?.Code,
                },
                description: reason is null
                    ? $"Cleared shortage reason on {detail.MaterialCode} of {request.RequestNumber}"
                    : $"Shortage reason {reason.Code} ({reason.NameEn}) set on {detail.MaterialCode} of {request.RequestNumber}",
                cancellationToken: innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>
    /// Đặt thẳng số thực đã lấy cho một dòng — đường vào của màn tablet, nơi
    /// người ở kho gõ con số chứ không quét QR.
    ///
    /// Backend tự quy con số ấy về đúng những lần quét mà bước hoàn tất đã biết
    /// xử lý: kiện nguyên theo FIFO trước, phần dư cuối ghi là hàng lẻ bóc từ
    /// kiện kế tiếp. Nhờ vậy tổng các kiện còn sẵn sàng vẫn bằng tồn của lô —
    /// không có hàng lẻ từ trên trời rơi xuống, và người quét kiện đó lần sau
    /// vẫn nhận đúng số còn lại.
    ///
    /// Gõ số nhỏ hơn số đang có thì hủy bớt lần quét gần nhất rồi bù lại phần
    /// lệch, nên ô Actual trên tablet luôn đúng bằng con số người dùng vừa gõ.
    /// </summary>
    public Task<PickingBoardDto> SetLineActualQuantityAsync(
        int requestId, int detailId, SetLineActualQuantityRequest input, CancellationToken ct = default) =>
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            var session = await RequireMySessionAsync(requestId, innerCt);
            var now     = _clock.UtcNow;

            // Khoá phiên ngay đầu giao dịch: hai lần gõ gần nhau trên cùng một
            // dòng đều đọc "đang có 0" rồi cùng cộng thêm, nên số nhảy gấp đôi.
            // Lệnh UPDATE này giữ khoá dòng phiên tới lúc commit, buộc lần thứ
            // hai phải đọc lại con số thật.
            await TouchSessionAsync(session.Id, now, innerCt);

            var detail = request.Details.FirstOrDefault(d => d.Id == detailId)
                         ?? throw new BusinessRuleException(
                             ErrorCodes.MaterialNotInRequest,
                             "This material line does not belong to the issue request being picked.");

            var target = input.Quantity;

            if (target < 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Actual quantity cannot be negative.");
            }

            if (target > detail.RequestedQuantity)
            {
                throw new BusinessRuleException(
                        ErrorCodes.ExceedsRequested,
                        $"{detail.MaterialCode}: actual {target:N0} exceeds the requested "
                        + $"{detail.RequestedQuantity:N0}.")
                    .With("materialCode", detail.MaterialCode)
                    .With("requestedQuantity", detail.RequestedQuantity);
            }

            var scanned = await GetScannedTotalsAsync(requestId, innerCt);
            var current = scanned.GetValueOrDefault(detail.Id, 0);

            if (target < current)
            {
                current = await ReduceLineToAsync(requestId, detail, current, target, now, innerCt);
            }

            if (target > current)
            {
                // Báo thiếu tồn ngay lúc gõ, không để người lấy hàng đi gom đủ
                // rồi mới biết ở bước hoàn tất.
                var available = await _inventory.GetAvailableAsync(
                    detail.MaterialId, request.WarehouseId, innerCt);

                if (available < target)
                {
                    throw new BusinessRuleException(
                            ErrorCodes.InsufficientStock,
                            $"Available stock of {detail.MaterialCode} is only {available:N0}.")
                        .With("materialCode", detail.MaterialCode)
                        .With("availableQuantity", available);
                }

                await AddLineQuantityAsync(request, session, detail, target - current, now, innerCt);
            }

            await _audit.LogAsync(
                AuditActions.PickingScan, AuditEntityTypes.IssueRequest, requestId,
                newValue: new { detail.MaterialCode, actualQuantity = target, entry = "Manual" },
                description: $"Set actual {target:N0} {detail.MaterialCode} on request {request.RequestNumber}",
                cancellationToken: innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>
    /// Quét mã vật tư ở kệ hàng (luồng barcode ba bước).
    ///
    /// Cái được quét là mã part dán trên thùng chứ không phải mã kiện: người
    /// lấy hàng đứng trước kệ, cầm thùng lên là quét, không soi tem từng kiện.
    /// Một lần quét ăn đúng một "size" với vật tư chia kiện và một đơn vị với
    /// vật tư đếm lẻ; lần quét cuối chỉ ăn phần còn thiếu, vì không ai quét
    /// được "nửa thùng" cho vừa số.
    ///
    /// Việc trừ vào kiện nào vẫn để <see cref="AddLineQuantityAsync"/> lo theo
    /// FIFO, y như khi gõ tay số thực tế: màn barcode chỉ đổi cách đếm, không
    /// đổi sổ sách kiện và lô.
    /// </summary>
    public Task<PickingBoardDto> ScanPartAsync(
        int requestId, ScanPartRequest input, CancellationToken ct = default) =>
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            var replay = await _picking.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await BuildBoardAsync(request, innerCt);
            }

            var session = await RequireMySessionAsync(requestId, innerCt);
            var now     = _clock.UtcNow;

            // Khoá phiên ngay đầu giao dịch: hai lần bóp cò sát nhau cùng đọc
            // "đang có 0" thì số nhảy gấp đôi (xem SetLineActualQuantityAsync).
            await TouchSessionAsync(session.Id, now, innerCt);

            var code = input.MaterialCode?.Trim() ?? string.Empty;

            var detail = request.Details.FirstOrDefault(
                             d => string.Equals(d.MaterialCode, code, StringComparison.OrdinalIgnoreCase))
                         ?? throw new BusinessRuleException(
                                 ErrorCodes.MaterialNotInRequest,
                                 $"Material {code} is not in issue request {request.RequestNumber}.")
                             .With("materialCode", code);

            var scanned   = await GetScannedTotalsAsync(requestId, innerCt);
            var current   = scanned.GetValueOrDefault(detail.Id, 0);
            var remaining = detail.RequestedQuantity - current;

            if (remaining <= 0)
            {
                throw new BusinessRuleException(
                        ErrorCodes.ExceedsRequested,
                        $"{detail.MaterialCode} has already been picked in full "
                        + $"({detail.RequestedQuantity:N0}).")
                    .With("materialCode", detail.MaterialCode)
                    .With("requestedQuantity", detail.RequestedQuantity);
            }

            var quantity = Math.Min(
                PartScan.StepFor(detail.PackingRequired, detail.MasterMaterialSize), remaining);

            // Báo thiếu tồn ngay lúc quét, không để người lấy hàng đi gom đủ
            // rồi mới biết ở bước hoàn tất.
            var available = await _inventory.GetAvailableAsync(
                detail.MaterialId, request.WarehouseId, innerCt);

            if (available < current + quantity)
            {
                throw new BusinessRuleException(
                        ErrorCodes.InsufficientStock,
                        $"Available stock of {detail.MaterialCode} is only {available:N0}.")
                    .With("materialCode", detail.MaterialCode)
                    .With("availableQuantity", available);
            }

            await AddLineQuantityAsync(
                request, session, detail, quantity, now, innerCt, input.ScanId, "Part scan");

            await _audit.LogAsync(
                AuditActions.PickingScan, AuditEntityTypes.IssueRequest, requestId,
                newValue: new { input.ScanId, detail.MaterialCode, quantity, type = "Part" },
                description: $"Scanned part {detail.MaterialCode} (+{quantity:N0}) "
                             + $"for {request.RequestNumber}",
                cancellationToken: innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>Nhập số lượng lẻ cho phần không đủ một kiện (spec 7.4).</summary>
    public Task<PickingBoardDto> AddLooseQuantityAsync(
        int requestId, LooseQuantityRequest input, CancellationToken ct = default) =>
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            var replay = await _picking.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await BuildBoardAsync(request, innerCt);
            }

            var session = await RequireMySessionAsync(requestId, innerCt);

            // Giữ khóa phiên NGAY, trước khi đọc tổng đã quét. TouchSession là
            // một UPDATE nên nó giữ khóa dòng tới hết giao dịch, và vì mỗi yêu
            // cầu chỉ có một phiên, hai lần quét song song phải xếp hàng. Chạm
            // phiên sau khi đã đọc tổng thì cả hai cùng đọc một con số cũ rồi
            // cùng ghi — tổng lấy ra vượt số yêu cầu.
            var now = _clock.UtcNow;
            await TouchSessionAsync(session.Id, now, innerCt);

            if (input.Quantity <= 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Quantity must be greater than 0.");
            }

            var detail = request.Details.FirstOrDefault(d => d.Id == input.IssueRequestDetailId)
                         ?? throw new BusinessRuleException(
                             ErrorCodes.MaterialNotInRequest,
                             "This material line does not belong to the issue request being picked.");

            var scanned = await GetScannedTotalsAsync(requestId, innerCt);
            var current = scanned.GetValueOrDefault(detail.Id, 0);

            if (current + input.Quantity > detail.RequestedQuantity)
            {
                throw new BusinessRuleException(
                        ErrorCodes.ExceedsRequested,
                        $"Entering {input.Quantity:N0} exceeds requested quantity: scanned {current:N0} of "
                        + $"{detail.RequestedQuantity:N0}.")
                    .With("scannedQuantity", current)
                    .With("requestedQuantity", detail.RequestedQuantity);
            }

            await EnsureLooseWithinPackSizeAsync(detail, input.Quantity, requestId, innerCt);

            var opened = await ResolveOpenedPackageAsync(detail, request, input, requestId, innerCt);

            // Báo thiếu tồn ngay lúc nhập, không để người lấy hàng đi gom đủ
            // rồi mới biết ở bước hoàn tất. Kiểm tra lại lần nữa lúc hoàn tất
            // dưới khóa dòng, vì số này có thể đổi giữa hai thời điểm.
            var available = await _inventory.GetAvailableAsync(detail.MaterialId, request.WarehouseId, innerCt);

            if (available < current + input.Quantity)
            {
                throw new BusinessRuleException(
                        ErrorCodes.InsufficientStock,
                        $"Available stock of {detail.MaterialCode} is only {available:N0}.")
                    .With("availableQuantity", available);
            }

            var scan = new PickingScan
            {
                PickingSessionId     = session.Id,
                IssueRequestId       = requestId,
                IssueRequestDetailId = detail.Id,
                ScanId               = input.ScanId,
                ScanType             = PickingScanTypes.Loose,
                PackageId            = opened?.Id,
                MaterialId           = detail.MaterialId,
                // Vật tư chia kiện: lô là lô của kiện bị mở. Vật tư không chia
                // kiện thì để trống và FIFO quyết ở bước hoàn tất, dưới khóa
                // dòng — chốt lô ngay lúc này thì con số ghi ra có thể đã cũ.
                LotId                = opened?.LotId,
                Quantity             = input.Quantity,
                ScannedByUserId      = _currentUser.UserId!.Value,
                DeviceId             = _currentUser.DeviceId,
                ClientScannedAt      = input.ClientScannedAt,
                Note                 = input.Note?.Trim(),
                CreatedAt            = now,
            };

            scan.Id = await _picking.InsertScanAsync(scan, innerCt);

            await _audit.LogAsync(
                AuditActions.PickingScan, AuditEntityTypes.IssueRequest, requestId,
                newValue: new
                {
                    scan.ScanId, detail.MaterialCode, input.Quantity, type = "Loose",
                    openedPackage = opened?.PackageNumber,
                },
                description: opened is null
                    ? $"Picked loose {input.Quantity:N0} {detail.MaterialCode} for {request.RequestNumber}"
                    : $"Picked loose {input.Quantity:N0} {detail.MaterialCode} from package {opened.PackageNumber} "
                      + $"for {request.RequestNumber}",
                cancellationToken: innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>
    /// Hủy một lần quét đã ghi nhầm.
    ///
    /// Spec không định nghĩa thao tác này (ghi lại ở OQ-14). Không có nó thì một
    /// lần quét nhầm kiện buộc phải bỏ cả yêu cầu, vì mọi con số đều bị khóa cho
    /// tới bước hoàn tất. Hủy chỉ đánh dấu, không xóa: tiến độ lấy hàng là bằng
    /// chứng ai đã làm gì, và lúc này chưa có gì chạm vào tồn kho.
    /// </summary>
    public Task<PickingBoardDto> VoidScanAsync(
        int requestId, int scanId, string reason, CancellationToken ct = default) =>
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new BusinessRuleException(ErrorCodes.ReasonRequired, "Reason is required to void a scan.");
            }

            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            await RequireMySessionAsync(requestId, innerCt);

            var scan = await _picking.GetScanByIdAsync(scanId, innerCt)
                       ?? throw new NotFoundException("Scan record not found.");

            if (scan.IssueRequestId != requestId)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "This scan does not belong to the issue request being picked.");
            }

            var now      = _clock.UtcNow;
            var affected = await _picking.VoidScanAsync(scanId, _currentUser.UserId!.Value, reason.Trim(), now, innerCt);

            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.ScanAlreadyVoided, "This scan has already been voided.");
            }

            await _audit.LogAsync(
                AuditActions.PickingScanVoid, AuditEntityTypes.IssueRequest, requestId,
                oldValue: new { scan.ScanType, scan.PackageNumber, scan.Quantity },
                newValue: new { reason = reason.Trim() },
                description: $"Voided picking scan on request {request.RequestNumber}",
                cancellationToken: innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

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
        NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            if (await _picking.GetTransactionByRequestAsync(requestId, innerCt) is not null)
            {
                throw new ConflictException(
                    ErrorCodes.AlreadyIssued, $"Issue request {request.RequestNumber} has already been issued.");
            }

            var session = await RequireCompleterSessionAsync(request, input.CloseShort, innerCt);
            var scans   = await _picking.GetScansAsync(requestId, includeVoided: false, innerCt);

            if (scans.Count == 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.NothingPicked, "Nothing has been scanned yet; cannot complete issue.");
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
                        ErrorCodes.PickingIncomplete,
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
                requestId, request.FulfillmentStatus, FulfillmentStatuses.Completed,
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

            return await BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>
    /// Thu hồi các phiên quá hạn (OQ-06). Job nền gọi; trả về số phiên đã thu.
    /// </summary>
    public async Task<int> ReapExpiredSessionsAsync(int batchSize, CancellationToken ct = default)
    {
        var now      = _clock.UtcNow;
        var expired  = await _picking.GetExpiredSessionsAsync(now, batchSize, ct);
        var released = 0;

        foreach (var session in expired)
        {
            // Mỗi phiên một transaction: một phiên hỏng không được kéo theo cả mẻ.
            try
            {
                await _uow.ExecuteInTransactionAsync(async innerCt =>
                {
                    var affected = await _picking.ReleaseSessionAsync(
                        session.Id, PickingReleaseTypes.AutoReleased, null,
                        $"No activity for {FormatMinutes(now - session.ExpiresAt)}", now, innerCt);

                    if (affected > 0)
                    {
                        // Ghi dưới tên người đang giữ chứ không phải "hệ thống":
                        // dòng audit này nói về phiên của họ, và người đọc log
                        // cần thấy ngay ai bị thu hồi.
                        await _audit.LogAsAsync(
                            session.ClaimedByUserId, session.ClaimedByUserName ?? "system",
                            AuditActions.PickingAutoRelease, AuditEntityTypes.PickingSession, session.Id,
                            description: $"Auto-released expired picking session for {session.RequestNumber} "
                                         + $"(expired {session.ExpiresAt:dd/MM/yyyy HH:mm} UTC)",
                            cancellationToken: innerCt);
                    }

                    return affected;
                }, cancellationToken: ct) ;

                released++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thu hồi được phiên lấy hàng {SessionId}.", session.Id);
            }
        }

        if (released > 0)
        {
            _logger.LogInformation("Đã tự thu hồi {Count} phiên lấy hàng quá hạn.", released);
        }

        return released;
    }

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
                        ErrorCodes.InsufficientStock,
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
    /// Tìm kiện bị mở để lấy phần lẻ.
    ///
    /// Với vật tư chia kiện, hàng lẻ không tự có: nó đến từ một kiện bị bóc ra.
    /// Bắt chỉ rõ kiện nào, rồi trừ đúng vào kiện đó ở bước hoàn tất, là cách
    /// duy nhất để tổng các kiện còn sẵn sàng vẫn bằng tồn của lô — tức là để
    /// người quét kiện đó lần sau nhận đúng số còn lại chứ không phải một cái
    /// vỏ. Vật tư không chia kiện thì không có kiện nào để mở.
    /// </summary>
    private async Task<Package?> ResolveOpenedPackageAsync(
        PickOrderLine detail, PickOrder request, LooseQuantityRequest input,
        int requestId, CancellationToken ct)
    {
        var number = input.PackageNumber?.Trim();

        if (!detail.PackingRequired)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(number))
        {
            throw new BusinessRuleException(
                    ErrorCodes.OpenedPackageRequired,
                    $"{detail.MaterialCode} has pack size {detail.MasterMaterialSize:N0}: please scan the opened package "
                    + "to pick loose quantity.")
                .With("materialCode", detail.MaterialCode);
        }

        var package = await _packages.GetByNumberForUpdateAsync(number, ct)
                      ?? throw new NotFoundException($"Package {number} not found.");

        if (package.MaterialId != detail.MaterialId)
        {
            throw new BusinessRuleException(
                    ErrorCodes.PackageWrongMaterial,
                    $"Package {package.PackageNumber} contains {package.MaterialCode}, "
                    + $"not {detail.MaterialCode}.")
                .With("packageNumber", package.PackageNumber);
        }

        if (package.WarehouseId != request.WarehouseId)
        {
            throw new BusinessRuleException(
                    ErrorCodes.PackageWrongWarehouse,
                    $"Package {package.PackageNumber} belongs to another warehouse.")
                .With("packageNumber", package.PackageNumber);
        }

        if (!PackageStatuses.IsPickable(package.Status))
        {
            throw new BusinessRuleException(
                    ErrorCodes.PackageNotAvailable,
                    $"Package {package.PackageNumber} is currently in '{PackageStatuses.Label(package.Status)}' status.")
                .With("packageNumber", package.PackageNumber);
        }

        await EnsureFifoAsync(detail, package, requestId, ct);

        // Tính cả lần quét của yêu cầu khác: kiện chỉ có chừng ấy hàng, không
        // phụ thuộc ai đang bóc nó.
        var onPackage = await _picking.GetActiveScansForPackageAsync(package.Id, ct);

        if (onPackage.Any(s => s.ScanType == PickingScanTypes.Package))
        {
            throw new ConflictException(
                    ErrorCodes.PackageAlreadyScanned,
                    $"Package {package.PackageNumber} has already been scanned as a full package and cannot be opened for loose picking.")
                .With("packageNumber", package.PackageNumber);
        }

        var left = package.Quantity - onPackage.Sum(s => s.Quantity);

        if (input.Quantity > left)
        {
            throw new BusinessRuleException(
                    ErrorCodes.InsufficientStock,
                    $"Package {package.PackageNumber} only has {left:N0} remaining.")
                .With("packageNumber", package.PackageNumber)
                .With("availableQuantity", left);
        }

        return package;
    }

    /// <summary>
    /// Vật tư bắt buộc chia kiện thì phần nhập lẻ của một dòng phải nhỏ hơn một
    /// kiện (spec 6.2, 7.4).
    ///
    /// Không có giới hạn này thì một yêu cầu 40 PCS có thể nhập lẻ đủ 40 và bỏ
    /// qua kiện hoàn toàn. Tồn của lô giảm đúng, sổ cái ghi đúng, đối chiếu vẫn
    /// báo khớp — nhưng các kiện trên lô đó vẫn mang trạng thái "sẵn sàng" dù
    /// hàng trong chúng đã đi mất. Người quét kiện tiếp theo chỉ biết mình đang
    /// cầm một kiện rỗng ở bước hoàn tất, sau khi đã đi gom hàng xong.
    ///
    /// Phần dư sau khi chia kiện luôn nhỏ hơn một kiện, nên đây đúng là mức
    /// hàng lẻ có thật trong kho.
    /// </summary>
    private async Task EnsureLooseWithinPackSizeAsync(
        PickOrderLine detail, decimal adding, int requestId, CancellationToken ct)
    {
        if (!detail.PackingRequired || detail.MasterMaterialSize <= 0)
        {
            return;
        }

        var scans = await _picking.GetScansAsync(requestId, includeVoided: false, ct);

        var looseSoFar = scans
            .Where(s => s.IssueRequestDetailId == detail.Id && s.ScanType == PickingScanTypes.Loose)
            .Sum(s => s.Quantity);


        if (looseSoFar + adding < detail.MasterMaterialSize)
        {
            return;
        }

        throw new BusinessRuleException(
                ErrorCodes.LooseExceedsPackSize,
                $"{detail.MaterialCode} has pack size {detail.MasterMaterialSize:N0}, so loose quantity must be "
                + $"less than {detail.MasterMaterialSize:N0}. Already entered loose: {looseSoFar:N0}; "
                + "please scan full packages for the remainder.")
            .With("masterMaterialSize", detail.MasterMaterialSize)
            .With("looseQuantity", looseSoFar);
    }

    /// <summary>
    /// OQ-04: vật tư ép FIFO thì chỉ được quét kiện thuộc lô cũ nhất còn hàng.
    /// Vật tư không ép thì lô nào cũng được, hệ thống chỉ gợi ý.
    /// </summary>
    /// <summary>
    /// Hạ số đã lấy của một dòng xuống không quá <paramref name="target"/> bằng
    /// cách hủy lần quét gần nhất trước. Hủy chứ không xóa: tiến độ lấy hàng là
    /// bằng chứng ai đã làm gì, và lúc này chưa có gì chạm vào tồn kho.
    /// </summary>
    private async Task<decimal> ReduceLineToAsync(
        int requestId, PickOrderLine detail, decimal current, decimal target,
        DateTime now, CancellationToken ct)
    {
        var scans = await _picking.GetScansAsync(requestId, includeVoided: false, ct);

        foreach (var scan in scans
                     .Where(s => s.IssueRequestDetailId == detail.Id)
                     .OrderByDescending(s => s.Id))
        {
            if (current <= target)
            {
                break;
            }

            var affected = await _picking.VoidScanAsync(
                scan.Id, _currentUser.UserId!.Value, "Actual quantity lowered on the tablet.", now, ct);

            if (affected == 0)
            {
                continue;
            }

            current -= scan.Quantity;
        }

        return current;
    }

    /// <summary>
    /// Bù thêm <paramref name="delta"/> cho một dòng: kiện nguyên theo FIFO
    /// trước, phần dư cuối ghi là hàng lẻ bóc từ kiện kế tiếp. Vật tư không chia
    /// kiện thì chỉ một lần ghi hàng lẻ, FIFO quyết ở bước hoàn tất.
    /// </summary>
    // scanId: mã lần quét của client, để gửi lại cùng mã không cộng hai lần
    // (QĐ-04). Một lần cộng có thể phải bóc nhiều kiện, nên chỉ bản ghi đầu
    // mang mã này; chừng đó đủ để lần chạy lại nhận ra mình đã chạy rồi.
    private async Task AddLineQuantityAsync(
        PickOrder request, PickingSession session, PickOrderLine detail,
        decimal delta, DateTime now, CancellationToken ct,
        Guid? scanId = null, string? note = null)
    {
        if (!detail.PackingRequired)
        {
            await InsertManualScanAsync(
                session, request, detail, PickingScanTypes.Loose, null, null, delta, now, ct,
                scanId, note);
            return;
        }

        // SP trả kiện đã xếp sẵn theo FIFO của lô, nên cứ lấy lần lượt là đúng
        // thứ tự spec 7.5 đòi.
        var packages  = await _packages.GetAvailableForTransferAsync(
            detail.MaterialId, request.WarehouseId, ct);
        var remaining = delta;

        foreach (var package in packages)
        {
            if (remaining <= 0)
            {
                break;
            }

            // Tính cả lần quét của yêu cầu khác: kiện chỉ có chừng ấy hàng,
            // không phụ thuộc ai đang bóc nó.
            var onPackage = await _picking.GetActiveScansForPackageAsync(package.Id, ct);
            var left      = package.Quantity - onPackage.Sum(s => s.Quantity);

            if (left <= 0)
            {
                continue;
            }

            var take = Math.Min(left, remaining);

            // Lấy trọn một kiện chưa ai đụng tới thì ghi là quét kiện; còn lại
            // là hàng lẻ bóc từ kiện ấy.
            var type = take == package.Quantity
                ? PickingScanTypes.Package
                : PickingScanTypes.Loose;

            await InsertManualScanAsync(
                session, request, detail, type, package.Id, package.LotId, take, now, ct,
                scanId, note);

            // Mã của client chỉ gắn được vào một bản ghi, nên nhả ra sau kiện đầu.
            scanId = null;

            remaining -= take;
        }

        if (remaining > 0)
        {
            throw new BusinessRuleException(
                    ErrorCodes.InsufficientStock,
                    $"{detail.MaterialCode}: only {delta - remaining:N0} of {delta:N0} could be taken from "
                    + "the packages on hand.")
                .With("materialCode", detail.MaterialCode)
                .With("shortQuantity", remaining);
        }
    }

    private async Task InsertManualScanAsync(
        PickingSession session, PickOrder request, PickOrderLine detail,
        string scanType, int? packageId, int? lotId, decimal quantity, DateTime now,
        CancellationToken ct, Guid? scanId = null, string? note = null)
    {
        var scan = new PickingScan
        {
            PickingSessionId     = session.Id,
            IssueRequestId       = request.Id,
            IssueRequestDetailId = detail.Id,
            ScanId               = scanId ?? Guid.NewGuid(),
            ScanType             = scanType,
            PackageId            = packageId,
            MaterialId           = detail.MaterialId,
            LotId                = lotId,
            Quantity             = quantity,
            ScannedByUserId      = _currentUser.UserId!.Value,
            DeviceId             = _currentUser.DeviceId,
            Note                 = note ?? "Manual entry",
            CreatedAt            = now,
        };

        scan.Id = await _picking.InsertScanAsync(scan, ct);
    }

    private async Task EnsureFifoAsync(
        PickOrderLine detail, Package package, int requestId, CancellationToken ct)
    {
        if (!detail.FifoRequired || package.LotId is null)
        {
            return;
        }

        var stock = await _inventory.GetLotStockForUpdateAsync(detail.MaterialId, package.WarehouseId, ct);

        // Trừ phần đã quét của chính yêu cầu này ra khỏi tồn từng lô trước khi
        // hỏi lô nào tới lượt.
        //
        // Tồn của lô chỉ giảm ở bước hoàn tất, nên nếu không trừ thì sau khi
        // quét hết kiện của lô cũ nhất, lô đó vẫn được coi là "còn hàng" và kiện
        // của lô kế tiếp bị chặn vì sai FIFO — chính ví dụ 120 đơn vị qua hai lô
        // của spec 7.5 sẽ không bao giờ hoàn thành được.
        var scannedByLot = await ScannedByLotAsync(requestId, detail.Id, ct);

        var remaining = stock.Select(l => l with
        {
            AvailableQuantity = l.AvailableQuantity - scannedByLot.GetValueOrDefault(l.LotId, 0),
        });

        var nextLot = FifoAllocator.NextLot(remaining);

        if (nextLot is null || nextLot.Value.LotId == package.LotId)
        {
            return;
        }

        throw new BusinessRuleException(
                ErrorCodes.FifoViolation,
                $"{detail.MaterialCode} requires FIFO picking. The oldest lot to pick first is "
                + $"{nextLot.Value.LotNumber} (received {nextLot.Value.ReceiptDate:dd/MM/yyyy}), "
                + $"not {package.LotNumber}.")
            .With("expectedLotNumber", nextLot.Value.LotNumber)
            .With("scannedLotNumber", package.LotNumber);
    }

    private static void EnsurePickable(PickOrder request)
    {
        // spec 7.2 bước 4: chỉ yêu cầu đã qua GPS mới được lấy hàng.
        if (request.ApprovalStatus != ApprovalStatuses.GpsApproved)
        {
            throw new BusinessRuleException(
                    ErrorCodes.RequestNotPickable,
                    $"Issue request {request.RequestNumber} has not been approved by GPS and cannot be picked yet.")
                .With("approvalStatus", request.ApprovalStatus);
        }

        if (request.FulfillmentStatus == FulfillmentStatuses.Completed)
        {
            throw new BusinessRuleException(
                ErrorCodes.AlreadyIssued, $"Issue request {request.RequestNumber} has already been fully issued.");
        }
    }

    /// <summary>Phiên đang hiệu lực và thuộc về người gọi; thiếu một trong hai là chặn.</summary>
    private async Task<PickingSession> RequireMySessionAsync(int requestId, CancellationToken ct)
    {
        var session = await _picking.GetActiveSessionAsync(requestId, ct)
                      ?? throw new BusinessRuleException(
                          ErrorCodes.NoActiveClaim,
                          "This request has not been claimed yet. Scan the Request QR to start picking.");

        if (session.ClaimedByUserId != _currentUser.UserId)
        {
            throw new ForbiddenException(
                    ErrorCodes.NotClaimOwner,
                    $"This request is currently being picked by {session.ClaimedByFullName ?? session.ClaimedByUserName}.")
                .With("claimedByFullName", session.ClaimedByFullName);
        }

        if (session.ExpiresAt <= _clock.UtcNow)
        {
            throw new ConflictException(
                    ErrorCodes.ClaimExpired,
                    "Picking session expired due to inactivity. Scan the Request QR again to continue.")
                .With("expiresAt", session.ExpiresAt);
        }

        return session;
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
                          ErrorCodes.NoActiveClaim,
                          "No active picking session exists for this request.");

        if (session.ClaimedByUserId == _currentUser.UserId)
        {
            return session;
        }

        // Đóng thiếu hộ phiên của người khác cũng là một kiểu cưỡng chế, nên
        // dùng chung đúng một quyền với force-release.
        if (closeShort && await CanForceReleaseAsync(ct))
        {
            return session;
        }

        throw new ForbiddenException(
                ErrorCodes.NotClaimOwner,
                $"This request is currently being picked by {session.ClaimedByFullName ?? session.ClaimedByUserName}.")
            .With("claimedByFullName", session.ClaimedByFullName);
    }

    /// <summary>
    /// Có được cưỡng chế lấy phiên khỏi tay người khác không — theo quyền
    /// <c>Picking.ForceRelease</c> trong <c>dbo.RolePermissions</c>, không
    /// theo tên role.
    /// </summary>
    private Task<bool> CanForceReleaseAsync(CancellationToken ct) =>
        _permissions.HasAnyPermissionAsync(
            _currentUser.Roles, [Policies.PickingForceRelease], ct);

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
                        ErrorCodes.PackageNotAvailable,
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
                        ErrorCodes.PackageNotAvailable,
                        $"Package {scan.PackageNumber} is no longer available with the quantity "
                        + $"that was scanned ({scan.Quantity:N0}).")
                    .With("packageNumber", scan.PackageNumber)
                    .With("scannedQuantity", scan.Quantity);
            }
        }
    }

    private async Task TouchSessionAsync(int sessionId, DateTime now, CancellationToken ct)
    {
        var timeout = ClaimTimeout;

        await _picking.TouchSessionAsync(sessionId, now, now.Add(timeout), ct);
    }

    /// <summary>Thời gian claim tự hết hạn (OQ-06). Kẹp trong khoảng hợp lý để cấu hình sai không khóa vĩnh viễn.</summary>
    private TimeSpan ClaimTimeout => TimeSpan.FromMinutes(Math.Clamp(_options.ClaimTimeoutMinutes, 1, 24 * 60));

    /// <summary>
    /// Số lượng đã quét của một dòng, gộp theo lô. Chỉ tính kiện: phần nhập lẻ
    /// chưa thuộc lô nào cho tới bước hoàn tất.
    /// </summary>
    private async Task<Dictionary<int, decimal>> ScannedByLotAsync(
        int requestId, int detailId, CancellationToken ct)
    {
        var scans = await _picking.GetScansAsync(requestId, includeVoided: false, ct);

        return scans
            .Where(s => s.IssueRequestDetailId == detailId && s.LotId is not null)
            .GroupBy(s => s.LotId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));
    }

    private async Task<Dictionary<int, decimal>> GetScannedTotalsAsync(int requestId, CancellationToken ct)
    {
        var scans = await _picking.GetScansAsync(requestId, includeVoided: false, ct);

        return scans
            .GroupBy(s => s.IssueRequestDetailId)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));
    }

    private Task AuditSessionAsync(
        string action, PickingSession session, PickOrder request, string description, CancellationToken ct) =>
        _audit.LogAsync(
            action, AuditEntityTypes.PickingSession, session.Id,
            newValue: new { request.RequestNumber, session.ClaimedByUserId, session.ExpiresAt },
            description: description,
            cancellationToken: ct);

    private static string FormatMinutes(TimeSpan elapsed) =>
        elapsed.TotalMinutes < 1 ? "less than a minute" : $"{elapsed.TotalMinutes:N0} minute(s)";

    // ------------------------------------------------------------- dựng DTO --

    private async Task<PickingBoardDto> BuildBoardAsync(PickOrder request, CancellationToken ct)
    {
        // Đọc toàn bộ Session + Scans + Transaction + LineMetrics (Scanned, Available,
        // NextFifoLot) trong 1 SP duy nhất thay vì 3 + 3×N round-trip (Phương án B).
        var board       = await _picking.GetBoardDataAsync(request.Id, ct);
        var session     = board.LatestSession;
        var scans       = board.Scans;
        var transaction = board.Transaction;
        var metricById  = board.LineMetrics.ToDictionary(m => m.IssueRequestDetailId);

        var lines = new List<PickingLineDto>(request.Details.Count);

        foreach (var detail in request.Details)
        {
            metricById.TryGetValue(detail.Id, out var metric);
            var scanned     = metric?.ScannedQuantity ?? 0m;
            var available   = metric?.AvailableQuantity ?? 0m;
            var nextFifoLot = metric?.NextFifoLotNumber;

            var isComplete = scanned >= detail.RequestedQuantity;

            lines.Add(new PickingLineDto(
                detail.Id, detail.LineNumber, detail.MaterialId,
                detail.MaterialCode ?? string.Empty, detail.MaterialName ?? string.Empty,
                detail.UomCode ?? string.Empty,
                detail.RequestedQuantity, scanned, detail.RequestedQuantity - scanned,
                detail.PackingRequired, detail.FifoRequired, detail.MasterMaterialSize,
                available, nextFifoLot,
                IsComplete: isComplete,
                ShortageReasonId: metric?.ShortageReasonId,
                ShortageReasonCode: metric?.ShortageReasonCode,
                ShortageReasonName: metric?.ShortageReasonName,
                ShortageReasonNameVi: metric?.ShortageReasonNameVi,
                // Dòng đã xử lý: lấy đủ, hoặc lấy thiếu nhưng đã chọn lý do.
                IsSettled: isComplete || metric?.ShortageReasonId is not null));
        }

        var totalRequested = request.Details.Sum(d => d.RequestedQuantity);
        var totalScanned   = lines.Sum(l => l.ScannedQuantity);
        var isMine         = session is { IsActive: true } && session.ClaimedByUserId == _currentUser.UserId;

        var shortLines        = lines.Where(l => !l.IsComplete).ToList();
        var settledShortCount = shortLines.Count(l => l.ShortageReasonId is not null);

        // Phần hoàn lại ngân sách nếu chốt phiếu ngay bây giờ: chênh lệch của
        // các dòng có tính ngân sách, tính theo đơn giá đã duyệt.
        var refundAmount = request.Details
            .Where(d => d.BudgetRequired)
            .Sum(d => decimal.Round(
                Math.Max(0, d.RequestedQuantity - (metricById.GetValueOrDefault(d.Id)?.ScannedQuantity ?? 0m))
                * d.UnitPrice, 2));

        return new PickingBoardDto(
            request.Id, request.RequestNumber,
            request.DepartmentName ?? string.Empty,
            request.WarehouseCode ?? string.Empty, request.WarehouseName ?? string.Empty,
            request.Purpose, request.ApprovalStatus, request.FulfillmentStatus,
            session is null ? null : ToDto(session, isMine),
            lines,
            [.. scans.Select(ToDto)],
            totalRequested, totalScanned,
            totalRequested == 0 ? 0 : decimal.Round(totalScanned / totalRequested * 100, 1),
            // Chỉ bật nút hoàn tất khi đã lấy đủ và chính mình đang giữ phiên.
            // Đóng thiếu hàng là một nút khác, có ô lý do riêng.
            CanComplete: transaction is null && isMine && lines.Count > 0 && lines.All(l => l.IsComplete),
            // Chốt thiếu: mọi dòng thiếu đều đã chọn lý do từ master, và đã lấy
            // được ít nhất một thứ (phiếu trắng thì không có gì để xuất).
            CanCloseShort: transaction is null && isMine && lines.Count > 0
                           && shortLines.Count > 0 && settledShortCount == shortLines.Count
                           && totalScanned > 0,
            ShortLineCount: shortLines.Count,
            SettledShortLineCount: settledShortCount,
            RefundAmount: refundAmount,
            HasAnythingPicked: totalScanned > 0,
            transaction is null ? null : ToDto(transaction));
    }

    private static PickingSessionDto ToDto(PickingSession s, bool isMine) =>
        new(s.Id, s.IssueRequestId, s.RequestNumber ?? string.Empty,
            s.ClaimedByUserId, s.ClaimedByUserName ?? string.Empty, s.ClaimedByFullName ?? string.Empty,
            s.ClaimedAt, s.ExpiresAt, s.LastScanAt, s.ReleasedAt,
            s.ReleaseType, s.ReleaseType is null ? null : PickingReleaseTypes.Label(s.ReleaseType),
            s.ReleaseReason, s.IsActive, isMine);

    private static PickingScanDto ToDto(PickingScan s) =>
        new(s.Id, s.ScanId, s.ScanType, PickingScanTypes.Label(s.ScanType),
            s.IssueRequestDetailId, s.MaterialCode ?? string.Empty, s.MaterialName ?? string.Empty,
            s.PackageNumber, s.LotNumber, s.Quantity,
            s.ScannedByFullName ?? string.Empty, s.CreatedAt, s.ClientScannedAt,
            s.IsVoided, s.VoidReason);

    private static IssueTransactionDto ToDto(IssueTransaction t) =>
        new(t.Id, t.TransactionNumber, t.IssueRequestId, t.RequestNumber ?? string.Empty,
            t.WarehouseCode ?? string.Empty, t.IssuedByFullName ?? string.Empty,
            t.TransactionDate, t.TotalQuantity, t.TotalAmount, t.IsShortClosed, t.ClosingReason,
            [.. t.Lines.Select(l => new IssueTransactionLineDto(
                l.Id, l.IssueRequestDetailId, l.MaterialCode ?? string.Empty, l.MaterialName ?? string.Empty,
                l.LotNumber ?? string.Empty, l.LotReceiptDate ?? default,
                l.Quantity, l.UnitCost, l.UnitPrice, l.Amount))]);
}
