using Microsoft.Extensions.Logging;

namespace MMS.Warehouse.Features.Picking;

/// <summary>Ghi nhận hàng đã lấy: quét kiện, quét mã vật tư, nhập số lẻ, bỏ lần quét. Một kiện một lần nhờ chỉ mục duy nhất trên PickingScans.</summary>
public sealed class PickingScanService(
    IPickingRepository picking,
    IPickingExceptionRepository exceptions,
    IPackageRepository packages,
    IPickOrderRepository requests,
    InventoryService inventory,
    IShortageReasonRepository catalog,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IAuditService audit,
    IDateTimeProvider clock,
    ILogger<PickingScanService> logger,
    PickingBoardService board,
    PickingSessionGuard guard)
{
    private readonly IPickingRepository _picking = picking;
    private readonly IPickingExceptionRepository _exceptions = exceptions;
    private readonly IPackageRepository _packages = packages;
    private readonly IPickOrderRepository _requests = requests;
    private readonly InventoryService _inventory = inventory;
    private readonly IShortageReasonRepository _catalog = catalog;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IAuditService _audit = audit;
    private readonly IDateTimeProvider _clock = clock;
    private readonly ILogger<PickingScanService> _logger = logger;
    private readonly PickingBoardService _board = board;
    private readonly PickingSessionGuard _guard = guard;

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
        WarehouseErrors.PackageNotFound or
        WarehouseErrors.PackageWrongWarehouse or
        WarehouseErrors.PackageNotAvailable or
        WarehouseErrors.PackageAlreadyScanned or
        WarehouseErrors.PackageWrongMaterial or
        WarehouseErrors.MaterialNotInRequest or
        WarehouseErrors.FifoViolation or
        WarehouseErrors.ExceedsRequested;

    private Task<PickingBoardDto> ScanPackageCoreAsync(
        int requestId, ScanPackageRequest input, CancellationToken ct) =>
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            // Gửi lại cùng ScanId thì trả nguyên trạng thái hiện tại. Đây là
            // Gửi lại cùng ScanId là retry do mạng chập chờn hoặc bấm/quét đúp
            // realtime (QĐ-04) — không tạo lần quét thứ hai.
            var replay = await _picking.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await _board.BuildBoardAsync(request, innerCt);
            }

            var session = await _guard.RequireMySessionAsync(requestId, innerCt);

            // Giữ khóa phiên NGAY, trước khi đọc tổng đã quét. TouchSession là
            // một UPDATE nên nó giữ khóa dòng tới hết giao dịch, và vì mỗi yêu
            // cầu chỉ có một phiên, hai lần quét song song phải xếp hàng. Chạm
            // phiên sau khi đã đọc tổng thì cả hai cùng đọc một con số cũ rồi
            // cùng ghi — tổng lấy ra vượt số yêu cầu.
            var now = _clock.UtcNow;
            await _guard.TouchSessionAsync(session.Id, now, innerCt);

            var package = await _packages.GetByNumberForUpdateAsync(input.PackageNumber.Trim(), innerCt)
                          ?? throw new NotFoundException(
                              WarehouseErrors.PackageNotFound,
                              $"No package found with number {input.PackageNumber}.");

            if (package.WarehouseId != request.WarehouseId)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.PackageWrongWarehouse,
                        $"Package {package.PackageNumber} belongs to another warehouse and cannot be picked for this request.")
                    .With("packageNumber", package.PackageNumber);
            }

            if (!PackageStatuses.IsPickable(package.Status))
            {
                throw new BusinessRuleException(
                        WarehouseErrors.PackageNotAvailable,
                        $"Package {package.PackageNumber} is currently in \"{PackageStatuses.Label(package.Status)}\" status and cannot be issued.")
                    .With("packageStatus", package.Status);
            }

            var alreadyScanned = await _picking.GetActiveScanForPackageAsync(package.Id, innerCt);

            if (alreadyScanned is not null)
            {
                throw new ConflictException(
                        WarehouseErrors.PackageAlreadyScanned,
                        $"Package {package.PackageNumber} has already been scanned for this or another request.")
                    .With("packageNumber", package.PackageNumber)
                    .With("scannedForRequestId", alreadyScanned.IssueRequestId);
            }

            var detail = request.Details.FirstOrDefault(d => d.MaterialId == package.MaterialId)
                         ?? throw new BusinessRuleException(
                                 WarehouseErrors.MaterialNotInRequest,
                                 $"Material {package.MaterialCode} is not in issue request {request.RequestNumber}.")
                             .With("materialCode", package.MaterialCode);

            var scanned = await _guard.GetScannedTotalsAsync(requestId, innerCt);
            var current = scanned.GetValueOrDefault(detail.Id, 0);

            if (current + package.Quantity > detail.RequestedQuantity)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.ExceedsRequested,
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

            return await _board.BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>
    /// Chọn / bỏ chọn lý do thiếu hàng cho một dòng (master dbo.ShortageReasons).
    /// Dòng lấy thiếu nhưng đã có lý do thì được tính là đã xử lý, nhờ vậy phiếu
    /// chốt được mà không phải lấy đủ. Ghi ngay khi người dùng chọn nên màn PC
    /// đang mở cùng phiếu thấy được qua SignalR.
    /// </summary>
    public Task<PickingBoardDto> SetLineShortageReasonAsync(
        int requestId, int detailId, SetLineShortageReasonRequest input, CancellationToken ct = default) =>
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            await _guard.RequireMySessionAsync(requestId, innerCt);

            var detail = request.Details.FirstOrDefault(d => d.Id == detailId)
                         ?? throw new BusinessRuleException(
                             WarehouseErrors.MaterialNotInRequest,
                             "This material line does not belong to the issue request being picked.");

            ShortageReason? reason = null;

            if (input.ShortageReasonId is int reasonId)
            {
                // Dòng đã lấy đủ thì không có gì để giải thích; chọn lý do lúc
                // này chỉ làm sai số liệu thiếu hụt.
                var scannedTotals = await _guard.GetScannedTotalsAsync(requestId, innerCt);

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

            return await _board.BuildBoardAsync(refreshed!, innerCt);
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
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            var session = await _guard.RequireMySessionAsync(requestId, innerCt);
            var now     = _clock.UtcNow;

            // Khoá phiên ngay đầu giao dịch: hai lần gõ gần nhau trên cùng một
            // dòng đều đọc "đang có 0" rồi cùng cộng thêm, nên số nhảy gấp đôi.
            // Lệnh UPDATE này giữ khoá dòng phiên tới lúc commit, buộc lần thứ
            // hai phải đọc lại con số thật.
            await _guard.TouchSessionAsync(session.Id, now, innerCt);

            var detail = request.Details.FirstOrDefault(d => d.Id == detailId)
                         ?? throw new BusinessRuleException(
                             WarehouseErrors.MaterialNotInRequest,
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
                        WarehouseErrors.ExceedsRequested,
                        $"{detail.MaterialCode}: actual {target:N0} exceeds the requested "
                        + $"{detail.RequestedQuantity:N0}.")
                    .With("materialCode", detail.MaterialCode)
                    .With("requestedQuantity", detail.RequestedQuantity);
            }

            var scanned = await _guard.GetScannedTotalsAsync(requestId, innerCt);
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
                            WarehouseErrors.InsufficientStock,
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

            return await _board.BuildBoardAsync(refreshed!, innerCt);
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
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            var replay = await _picking.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await _board.BuildBoardAsync(request, innerCt);
            }

            var session = await _guard.RequireMySessionAsync(requestId, innerCt);
            var now     = _clock.UtcNow;

            // Khoá phiên ngay đầu giao dịch: hai lần bóp cò sát nhau cùng đọc
            // "đang có 0" thì số nhảy gấp đôi (xem SetLineActualQuantityAsync).
            await _guard.TouchSessionAsync(session.Id, now, innerCt);

            var code = input.MaterialCode?.Trim() ?? string.Empty;

            var detail = request.Details.FirstOrDefault(
                             d => string.Equals(d.MaterialCode, code, StringComparison.OrdinalIgnoreCase))
                         ?? throw new BusinessRuleException(
                                 WarehouseErrors.MaterialNotInRequest,
                                 $"Material {code} is not in issue request {request.RequestNumber}.")
                             .With("materialCode", code);

            var scanned   = await _guard.GetScannedTotalsAsync(requestId, innerCt);
            var current   = scanned.GetValueOrDefault(detail.Id, 0);
            var remaining = detail.RequestedQuantity - current;

            if (remaining <= 0)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.ExceedsRequested,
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
                        WarehouseErrors.InsufficientStock,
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

            return await _board.BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

    /// <summary>Nhập số lượng lẻ cho phần không đủ một kiện (spec 7.4).</summary>
    public Task<PickingBoardDto> AddLooseQuantityAsync(
        int requestId, LooseQuantityRequest input, CancellationToken ct = default) =>
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            var replay = await _picking.GetScanByScanIdAsync(input.ScanId, innerCt);

            if (replay is not null)
            {
                return await _board.BuildBoardAsync(request, innerCt);
            }

            var session = await _guard.RequireMySessionAsync(requestId, innerCt);

            // Giữ khóa phiên NGAY, trước khi đọc tổng đã quét. TouchSession là
            // một UPDATE nên nó giữ khóa dòng tới hết giao dịch, và vì mỗi yêu
            // cầu chỉ có một phiên, hai lần quét song song phải xếp hàng. Chạm
            // phiên sau khi đã đọc tổng thì cả hai cùng đọc một con số cũ rồi
            // cùng ghi — tổng lấy ra vượt số yêu cầu.
            var now = _clock.UtcNow;
            await _guard.TouchSessionAsync(session.Id, now, innerCt);

            if (input.Quantity <= 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed, "Quantity must be greater than 0.");
            }

            var detail = request.Details.FirstOrDefault(d => d.Id == input.IssueRequestDetailId)
                         ?? throw new BusinessRuleException(
                             WarehouseErrors.MaterialNotInRequest,
                             "This material line does not belong to the issue request being picked.");

            var scanned = await _guard.GetScannedTotalsAsync(requestId, innerCt);
            var current = scanned.GetValueOrDefault(detail.Id, 0);

            if (current + input.Quantity > detail.RequestedQuantity)
            {
                throw new BusinessRuleException(
                        WarehouseErrors.ExceedsRequested,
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
                        WarehouseErrors.InsufficientStock,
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

            return await _board.BuildBoardAsync(refreshed!, innerCt);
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
        _board.NotifyAsync(_uow.ExecuteInTransactionAsync(async innerCt =>
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new BusinessRuleException(ErrorCodes.ReasonRequired, "Reason is required to void a scan.");
            }

            var request = await _requests.GetByIdAsync(requestId, innerCt)
                          ?? throw new NotFoundException("Issue request not found.");

            await _guard.RequireMySessionAsync(requestId, innerCt);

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
                throw new ConflictException(WarehouseErrors.ScanAlreadyVoided, "This scan has already been voided.");
            }

            await _audit.LogAsync(
                AuditActions.PickingScanVoid, AuditEntityTypes.IssueRequest, requestId,
                oldValue: new { scan.ScanType, scan.PackageNumber, scan.Quantity },
                newValue: new { reason = reason.Trim() },
                description: $"Voided picking scan on request {request.RequestNumber}",
                cancellationToken: innerCt);

            var refreshed = await _requests.GetByIdAsync(requestId, innerCt);

            return await _board.BuildBoardAsync(refreshed!, innerCt);
        }, cancellationToken: ct), ct);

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
                    WarehouseErrors.OpenedPackageRequired,
                    $"{detail.MaterialCode} has pack size {detail.MasterMaterialSize:N0}: please scan the opened package "
                    + "to pick loose quantity.")
                .With("materialCode", detail.MaterialCode);
        }

        var package = await _packages.GetByNumberForUpdateAsync(number, ct)
                      ?? throw new NotFoundException($"Package {number} not found.");

        if (package.MaterialId != detail.MaterialId)
        {
            throw new BusinessRuleException(
                    WarehouseErrors.PackageWrongMaterial,
                    $"Package {package.PackageNumber} contains {package.MaterialCode}, "
                    + $"not {detail.MaterialCode}.")
                .With("packageNumber", package.PackageNumber);
        }

        if (package.WarehouseId != request.WarehouseId)
        {
            throw new BusinessRuleException(
                    WarehouseErrors.PackageWrongWarehouse,
                    $"Package {package.PackageNumber} belongs to another warehouse.")
                .With("packageNumber", package.PackageNumber);
        }

        if (!PackageStatuses.IsPickable(package.Status))
        {
            throw new BusinessRuleException(
                    WarehouseErrors.PackageNotAvailable,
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
                    WarehouseErrors.PackageAlreadyScanned,
                    $"Package {package.PackageNumber} has already been scanned as a full package and cannot be opened for loose picking.")
                .With("packageNumber", package.PackageNumber);
        }

        var left = package.Quantity - onPackage.Sum(s => s.Quantity);

        if (input.Quantity > left)
        {
            throw new BusinessRuleException(
                    WarehouseErrors.InsufficientStock,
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
                WarehouseErrors.LooseExceedsPackSize,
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
        var packages  = await _packages.GetAvailableByMaterialAsync(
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
                    WarehouseErrors.InsufficientStock,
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
                WarehouseErrors.FifoViolation,
                $"{detail.MaterialCode} requires FIFO picking. The oldest lot to pick first is "
                + $"{nextLot.Value.LotNumber} (received {nextLot.Value.ReceiptDate:dd/MM/yyyy}), "
                + $"not {package.LotNumber}.")
            .With("expectedLotNumber", nextLot.Value.LotNumber)
            .With("scannedLotNumber", package.LotNumber);
    }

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
}
