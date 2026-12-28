using Microsoft.Extensions.Logging;

namespace MMS.Warehouse.Features.Picking;

/// <summary>Đọc bảng lấy hàng, hàng chờ, và báo cho các màn đang mở khi bảng đổi.</summary>
public sealed class PickingBoardService(
    IPickingRepository picking,
    IPickingExceptionRepository exceptions,
    IPickOrderRepository requests,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IPickingNotifier notifier,
    ILogger<PickingBoardService> logger,
    PickOrderAccessPolicy access)
{
    private readonly IPickingRepository _picking = picking;
    private readonly IPickingExceptionRepository _exceptions = exceptions;
    private readonly IPickOrderRepository _requests = requests;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IDateTimeProvider _clock = clock;
    private readonly IPickingNotifier _notifier = notifier;
    private readonly ILogger<PickingBoardService> _logger = logger;
    private readonly PickOrderAccessPolicy _access = access;

    /// <summary>
    /// Chạy thao tác đổi bảng rồi báo cho các màn hình đang mở phiếu đó. Gọi
    /// SAU khi transaction đã commit: báo sớm hơn thì client đọc lại còn thấy
    /// dữ liệu cũ. Kênh đẩy hỏng không được làm hỏng thao tác đã ghi xong.
    /// </summary>
    internal async Task<PickingBoardDto> NotifyAsync(Task<PickingBoardDto> work, CancellationToken ct)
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

    // --------------------------------------------------------------- quét --

    public async Task<IReadOnlyList<PickingExceptionLogDto>> GetExceptionsAsync(
        int requestId, CancellationToken ct = default)
    {
        var request = await _requests.GetByIdAsync(requestId, ct)
                      ?? throw new NotFoundException("Issue request not found.");

        await _access.EnsureCanReadAsync(request, ct);

        return await _exceptions.GetPickingExceptionsByRequestAsync(requestId, ct);
    }

    // ------------------------------------------------------------- dựng DTO --

    internal async Task<PickingBoardDto> BuildBoardAsync(PickOrder request, CancellationToken ct)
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
