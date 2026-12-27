using Microsoft.Extensions.Logging;

namespace MMS.Warehousing;

/// <summary>
/// Nơi duy nhất được phép thay đổi tồn kho (spec 10.3).
///
/// Cùng kỷ luật với <see cref="BudgetService"/>: mọi thay đổi đều đi qua đây,
/// bắt buộc nằm trong transaction của nghiệp vụ gọi nó, và không có đường nào
/// trừ tồn mà không ghi sổ cái. Kho và sổ cái lệch nhau là loại lỗi không sửa
/// lại được bằng cách nào rẻ, nên nó phải không xảy ra được.
/// </summary>
public sealed class InventoryService
{
    private readonly IInventoryRepository       _inventory;
    private readonly IUnitOfWork                _uow;
    private readonly ICurrentUser               _currentUser;
    private readonly IDateTimeProvider          _clock;
    private readonly FiscalPeriodGuard           _period;
    private readonly ILogger<InventoryService>   _logger;

    public InventoryService(
        IInventoryRepository inventory,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        FiscalPeriodGuard period,
        ILogger<InventoryService> logger)
    {
        _inventory   = inventory;
        _uow         = uow;
        _currentUser = currentUser;
        _clock       = clock;
        _period      = period;
        _logger      = logger;
    }

    // ------------------------------------------------------------------ đọc --

    public async Task<PagedResult<InventoryBalanceDto>> SearchBalancesAsync(
        PagedQuery query, int? materialId, int? warehouseId, bool belowMinOnly, CancellationToken ct = default)
    {
        var result = await _inventory.SearchBalancesAsync(query, materialId, warehouseId, belowMinOnly, ct);

        return result.Map(ToDto);
    }

    public async Task<IReadOnlyList<InventoryLotDto>> GetLotsAsync(
        int materialId, int warehouseId, CancellationToken ct = default)
    {
        var lots = await _inventory.GetLotsAsync(materialId, warehouseId, onlyAvailable: false, ct);

        // Thứ hạng FIFO tính ở đây chứ không ở SQL: cùng một quy tắc với
        // FifoAllocator thì phải cùng một đoạn mã, nếu không hai nơi sẽ trôi xa
        // nhau và màn hình sẽ nói khác với việc hệ thống thực sự làm.
        var rank = FifoAllocator
            .InFifoOrder(lots.Select(l => new LotStock(
                l.Id, l.LotNumber, l.ReceiptDate, l.AvailableQuantity, l.UnitCost)))
            .Select((l, i) => (l.LotId, Rank: i + 1))
            .ToDictionary(x => x.LotId, x => x.Rank);

        return [.. lots.Select(l => ToDto(l, rank.GetValueOrDefault(l.Id, 0)))];
    }

    public async Task<PagedResult<InventoryLedgerDto>> SearchLedgerAsync(
        PagedQuery query, int? materialId, int? warehouseId, string? transactionType,
        CancellationToken ct = default)
    {
        var result = await _inventory.SearchLedgerAsync(query, materialId, warehouseId, transactionType, ct);

        return result.Map(ToLedgerDto);
    }

    public async Task<OutboundStockBoardDto> GetOutboundStockAsync(
        PagedQuery query, StockMovementFilter filter, CancellationToken ct = default)
    {
        var snap = await _inventory.GetOutboundStockAsync(query, filter, ct);

        return new OutboundStockBoardDto(
            snap.Kpi,
            snap.Summaries,
            snap.Ledger.Map(ToLedgerDto),
            snap.RecentIssues);
    }

    /// <summary>
    /// Ma trận xuất kho theo ngày trong kỳ: mặc định kỳ tháng hiện tại, chỉ sinh
    /// cột cho các ngày đã có dữ liệu (không sinh ngày tương lai), tính tồn cuối
    /// ngày chính xác từ OpeningStock + biến động từng ngày (không có tiền).
    /// </summary>
    public async Task<OutboundDailyMatrixDto> GetOutboundDailyMatrixAsync(
        OutboundDailyMatrixFilter filter, CancellationToken ct = default)
    {
        var tzOffset = Math.Clamp(filter.TzOffsetMinutes, -720, 840);
        var localNow = DateTime.UtcNow.AddMinutes(tzOffset);
        var localToday = DateOnly.FromDateTime(localNow);

        var fromDate = filter.FromDate ?? new DateOnly(localToday.Year, localToday.Month, 1);
        var toDate = filter.ToDate ?? new DateOnly(
            localToday.Year, localToday.Month, DateTime.DaysInMonth(localToday.Year, localToday.Month));

        if (toDate < fromDate)
        {
            (fromDate, toDate) = (toDate, fromDate);
        }

        // Giới hạn tối đa 62 ngày một lần truy vấn để bảng cuộn ngang luôn mượt.
        if (toDate.DayNumber - fromDate.DayNumber > 61)
        {
            toDate = fromDate.AddDays(61);
        }

        // Không sinh dữ liệu cho các ngày tương lai chưa tới.
        var effectiveTo = toDate > localToday ? localToday : toDate;
        if (effectiveTo < fromDate)
        {
            var emptyFromUtc = fromDate.ToDateTime(TimeOnly.MinValue).AddMinutes(-tzOffset);
            var emptySnap = await _inventory.GetOutboundDailyMatrixAsync(
                emptyFromUtc, emptyFromUtc, tzOffset,
                filter.WarehouseId, filter.TransactionType, filter.Material, ct);

            var emptyRows = emptySnap.Rows.Select(r => new OutboundDailyRowDto(
                r.MaterialId, r.MaterialCode, r.MaterialName, r.UomCode, r.MinStock,
                r.WarehouseId, r.WarehouseCode, r.WarehouseName,
                r.OpeningStock, 0m, r.CurrentStock, [])).ToList();

            return new OutboundDailyMatrixDto(fromDate, toDate, [], emptyRows);
        }

        var fromUtc = fromDate.ToDateTime(TimeOnly.MinValue).AddMinutes(-tzOffset);
        var toUtc = effectiveTo.ToDateTime(new TimeOnly(23, 59, 59, 999)).AddMinutes(-tzOffset);

        var snap = await _inventory.GetOutboundDailyMatrixAsync(
            fromUtc, toUtc, tzOffset,
            filter.WarehouseId, filter.TransactionType, filter.Material, ct);

        // Sinh liên tục từng ngày từ fromDate tới effectiveTo (= min(toDate, hôm nay)):
        // đủ 01/12..23/12 để theo dõi tồn liên tục, KHÔNG sinh ngày tương lai (24..31/12).
        var activeDates = new List<DateOnly>(effectiveTo.DayNumber - fromDate.DayNumber + 1);
        for (var d = fromDate; d <= effectiveTo; d = d.AddDays(1))
        {
            activeDates.Add(d);
        }

        var movesByKey = snap.Movements
            .GroupBy(m => (m.MaterialId, m.WarehouseId))
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(m => m.LocalDate).ToList());

        var rows = new List<OutboundDailyRowDto>(snap.Rows.Count);
        foreach (var baseRow in snap.Rows)
        {
            movesByKey.TryGetValue((baseRow.MaterialId, baseRow.WarehouseId), out var itemMoves);
            var moveMap = itemMoves?.ToDictionary(m => DateOnly.FromDateTime(m.LocalDate))
                ?? new Dictionary<DateOnly, OutboundDailyMoveRow>();

            var running = baseRow.OpeningStock;
            var totalOut = 0m;
            var cells = new List<OutboundDailyCellDto>(activeDates.Count);

            foreach (var d in activeDates)
            {
                decimal dayOut = 0m;
                if (moveMap.TryGetValue(d, out var mv))
                {
                    running += mv.DayIn - mv.DayAllOut;
                    dayOut = mv.DayOut;
                    totalOut += dayOut;
                }

                cells.Add(new OutboundDailyCellDto(d, dayOut, running));
            }

            rows.Add(new OutboundDailyRowDto(
                baseRow.MaterialId,
                baseRow.MaterialCode,
                baseRow.MaterialName,
                baseRow.UomCode,
                baseRow.MinStock,
                baseRow.WarehouseId,
                baseRow.WarehouseCode,
                baseRow.WarehouseName,
                baseRow.OpeningStock,
                totalOut,
                baseRow.CurrentStock,
                cells));
        }

        return new OutboundDailyMatrixDto(fromDate, toDate, activeDates, rows);
    }

    /// <summary>
    /// Ma trận nhập kho theo ngày trong kỳ: mặc định kỳ tháng hiện tại, chỉ sinh
    /// cột tới hôm nay (không sinh ngày tương lai), tính tồn cuối ngày chính xác
    /// từ OpeningStock + biến động từng ngày (không có tiền).
    /// </summary>
    public async Task<InboundDailyMatrixDto> GetInboundDailyMatrixAsync(
        OutboundDailyMatrixFilter filter, CancellationToken ct = default)
    {
        var (tzOffset, fromDate, toDate, effectiveTo) = ResolvePeriod(
            filter.FromDate, filter.ToDate, filter.TzOffsetMinutes);

        if (effectiveTo < fromDate)
        {
            var emptyFromUtc = fromDate.ToDateTime(TimeOnly.MinValue).AddMinutes(-tzOffset);
            var emptySnap = await _inventory.GetInboundDailyMatrixAsync(
                emptyFromUtc, emptyFromUtc, tzOffset,
                filter.WarehouseId, filter.TransactionType, filter.Material, ct);

            var emptyRows = emptySnap.Rows.Select(r => new InboundDailyRowDto(
                r.MaterialId, r.MaterialCode, r.MaterialName, r.UomCode, r.MinStock,
                r.WarehouseId, r.WarehouseCode, r.WarehouseName,
                r.OpeningStock, 0m, r.CurrentStock, [])).ToList();

            return new InboundDailyMatrixDto(fromDate, toDate, [], emptyRows);
        }

        var fromUtc = fromDate.ToDateTime(TimeOnly.MinValue).AddMinutes(-tzOffset);
        var toUtc = effectiveTo.ToDateTime(new TimeOnly(23, 59, 59, 999)).AddMinutes(-tzOffset);

        var snap = await _inventory.GetInboundDailyMatrixAsync(
            fromUtc, toUtc, tzOffset,
            filter.WarehouseId, filter.TransactionType, filter.Material, ct);

        var activeDates = BuildDateList(fromDate, effectiveTo);

        var movesByKey = snap.Movements
            .GroupBy(m => (m.MaterialId, m.WarehouseId))
            .ToDictionary(
                g => g.Key,
                g => g.ToDictionary(m => DateOnly.FromDateTime(m.LocalDate)));

        var rows = new List<InboundDailyRowDto>(snap.Rows.Count);
        foreach (var baseRow in snap.Rows)
        {
            movesByKey.TryGetValue((baseRow.MaterialId, baseRow.WarehouseId), out var moveMap);

            var running = baseRow.OpeningStock;
            var totalIn = 0m;
            var cells = new List<InboundDailyCellDto>(activeDates.Count);

            foreach (var d in activeDates)
            {
                decimal dayIn = 0m;
                if (moveMap is not null && moveMap.TryGetValue(d, out var mv))
                {
                    running += mv.DayAllIn - mv.DayAllOut;
                    dayIn = mv.DayIn;
                    totalIn += dayIn;
                }

                cells.Add(new InboundDailyCellDto(d, dayIn, running));
            }

            rows.Add(new InboundDailyRowDto(
                baseRow.MaterialId,
                baseRow.MaterialCode,
                baseRow.MaterialName,
                baseRow.UomCode,
                baseRow.MinStock,
                baseRow.WarehouseId,
                baseRow.WarehouseCode,
                baseRow.WarehouseName,
                baseRow.OpeningStock,
                totalIn,
                baseRow.CurrentStock,
                cells));
        }

        return new InboundDailyMatrixDto(fromDate, toDate, activeDates, rows);
    }

    /// <summary>
    /// Ma trận đối soát tồn kho đầu kỳ -> (In / Out) theo ngày -> Total In / Total Out / Cuối kỳ.
    /// Bao gồm mọi bút toán InventoryLedger để ClosingStock khớp 100% CurrentStock.
    /// </summary>
    public async Task<InventoryDailyReconciliationDto> GetDailyReconciliationAsync(
        InventoryDailyReconciliationFilter filter, CancellationToken ct = default)
    {
        var (tzOffset, fromDate, toDate, effectiveTo) = ResolvePeriod(
            filter.FromDate, filter.ToDate, filter.TzOffsetMinutes);

        if (effectiveTo < fromDate)
        {
            var emptyFromUtc = fromDate.ToDateTime(TimeOnly.MinValue).AddMinutes(-tzOffset);
            var emptySnap = await _inventory.GetDailyReconciliationAsync(
                emptyFromUtc, emptyFromUtc, tzOffset,
                filter.WarehouseId, filter.Material, ct);

            var emptyRows = emptySnap.Rows.Select(r => new InventoryDailyReconRowDto(
                r.MaterialId, r.MaterialCode, r.MaterialName, r.UomCode, r.MinStock,
                r.WarehouseId, r.WarehouseCode, r.WarehouseName,
                r.OpeningStock, 0m, 0m, r.OpeningStock, r.CurrentStock, [])).ToList();

            return new InventoryDailyReconciliationDto(fromDate, toDate, [], emptyRows);
        }

        var fromUtc = fromDate.ToDateTime(TimeOnly.MinValue).AddMinutes(-tzOffset);
        var toUtc = effectiveTo.ToDateTime(new TimeOnly(23, 59, 59, 999)).AddMinutes(-tzOffset);

        var snap = await _inventory.GetDailyReconciliationAsync(
            fromUtc, toUtc, tzOffset,
            filter.WarehouseId, filter.Material, ct);

        var activeDates = BuildDateList(fromDate, effectiveTo);

        var movesByKey = snap.Movements
            .GroupBy(m => (m.MaterialId, m.WarehouseId))
            .ToDictionary(
                g => g.Key,
                g => g.ToDictionary(m => DateOnly.FromDateTime(m.LocalDate)));

        var rows = new List<InventoryDailyReconRowDto>(snap.Rows.Count);
        foreach (var baseRow in snap.Rows)
        {
            movesByKey.TryGetValue((baseRow.MaterialId, baseRow.WarehouseId), out var moveMap);

            var running = baseRow.OpeningStock;
            var totalIn = 0m;
            var totalOut = 0m;
            var cells = new List<InventoryDailyReconCellDto>(activeDates.Count);

            foreach (var d in activeDates)
            {
                decimal dayIn = 0m;
                decimal dayOut = 0m;
                if (moveMap is not null && moveMap.TryGetValue(d, out var mv))
                {
                    dayIn = mv.DayIn;
                    dayOut = mv.DayOut;
                    running += dayIn - dayOut;
                    totalIn += dayIn;
                    totalOut += dayOut;
                }

                cells.Add(new InventoryDailyReconCellDto(d, dayIn, dayOut, running));
            }

            rows.Add(new InventoryDailyReconRowDto(
                baseRow.MaterialId,
                baseRow.MaterialCode,
                baseRow.MaterialName,
                baseRow.UomCode,
                baseRow.MinStock,
                baseRow.WarehouseId,
                baseRow.WarehouseCode,
                baseRow.WarehouseName,
                baseRow.OpeningStock,
                totalIn,
                totalOut,
                running,
                baseRow.CurrentStock,
                cells));
        }

        return new InventoryDailyReconciliationDto(fromDate, toDate, activeDates, rows);
    }

    private static (int TzOffset, DateOnly FromDate, DateOnly ToDate, DateOnly EffectiveTo) ResolvePeriod(
        DateOnly? fromInput, DateOnly? toInput, int tzOffsetMinutes)
    {
        var tzOffset = Math.Clamp(tzOffsetMinutes, -720, 840);
        var localToday = DateOnly.FromDateTime(DateTime.UtcNow.AddMinutes(tzOffset));

        var fromDate = fromInput ?? new DateOnly(localToday.Year, localToday.Month, 1);
        var toDate = toInput ?? new DateOnly(
            localToday.Year, localToday.Month, DateTime.DaysInMonth(localToday.Year, localToday.Month));

        if (toDate < fromDate)
        {
            (fromDate, toDate) = (toDate, fromDate);
        }

        if (toDate.DayNumber - fromDate.DayNumber > 61)
        {
            toDate = fromDate.AddDays(61);
        }

        var effectiveTo = toDate > localToday ? localToday : toDate;
        return (tzOffset, fromDate, toDate, effectiveTo);
    }

    private static List<DateOnly> BuildDateList(DateOnly fromDate, DateOnly effectiveTo)
    {
        var dates = new List<DateOnly>(effectiveTo.DayNumber - fromDate.DayNumber + 1);
        for (var d = fromDate; d <= effectiveTo; d = d.AddDays(1))
        {
            dates.Add(d);
        }
        return dates;
    }

    private static InventoryLedgerDto ToLedgerDto(InventoryLedgerEntry e) => new(
        e.Id, e.TransactionType, LedgerLabel(e.TransactionType),
        e.MaterialCode ?? string.Empty, e.MaterialName ?? string.Empty,
        e.WarehouseCode ?? string.Empty, e.LotNumber,
        e.QuantityIn, e.QuantityOut, e.BalanceAfter,
        e.ReferenceType, e.ReferenceNo, e.UserName, e.Note, e.CreatedAt);

    public async Task<IReadOnlyList<InventoryReconciliationDto>> ReconcileAsync(
        int? warehouseId, CancellationToken ct = default) =>
        [.. (await _inventory.ReconcileAsync(warehouseId, ct)).Select(r => new InventoryReconciliationDto(
            r.MaterialCode, r.WarehouseCode, r.BalanceOnHand, r.LedgerOnHand, r.LotOnHand,
            r.PackageOnHand, r.ExcessPackageLots, r.IsMatched))];

    /// <summary>
    /// Đổi phần đang trên đường của một kho (spec 11.2).
    ///
    /// Hàng rời kho nguồn lúc xuất chuyển và chỉ vào kho đích lúc kho đích xác
    /// nhận; quãng ở giữa được đếm ở đây. Không đi qua sổ cái: sổ cái ghi hàng
    /// vào và ra một kho, còn InTransit là trạng thái của hàng đang đi, không
    /// phải một lần nhập hay xuất.
    /// </summary>
    public async Task ChangeInTransitAsync(
        int materialId, int warehouseId, decimal delta, CancellationToken ct = default)
    {
        RequireTransaction();

        if (delta == 0)
        {
            return;
        }

        var affected = await _inventory.AddInTransitAsync(materialId, warehouseId, delta, ct);

        if (affected == 0)
        {
            throw new BusinessRuleException(
                    ErrorCodes.InsufficientStock,
                    "In-transit quantity mismatch: unable to deduct the in-transit balance.")
                .With("materialId", materialId)
                .With("warehouseId", warehouseId)
                .With("delta", delta);
        }
    }

    /// <summary>Tồn gộp theo vị trí lưu (spec 10.1, 15.1).</summary>
    public async Task<IReadOnlyList<BinStockDto>> GetStockByBinAsync(
        int? warehouseId, int? materialId, CancellationToken ct = default) =>
        [.. (await _inventory.GetStockByBinAsync(warehouseId, materialId, ct)).Select(r =>
            new BinStockDto(
                r.WarehouseCode, r.BinCode, r.BinName, r.MaterialCode, r.MaterialName, r.UomCode,
                r.OnHandQuantity, r.AvailableQuantity, r.LotCount, r.PackageCount,
                r.OldestReceiptDate))];

    /// <summary>Tồn khả dụng của một vật tư tại một kho; 0 khi chưa có dòng số dư.</summary>
    public async Task<decimal> GetAvailableAsync(int materialId, int warehouseId, CancellationToken ct = default) =>
        (await _inventory.GetBalanceAsync(materialId, warehouseId, ct))?.AvailableQuantity ?? 0;

    /// <summary>Tồn theo lô kèm khóa ghi, dùng khi tính phân bổ FIFO.</summary>
    public Task<IReadOnlyList<LotStock>> GetLotStockForUpdateAsync(
        int materialId, int warehouseId, CancellationToken ct = default) =>
        _inventory.GetLotStockForUpdateAsync(materialId, warehouseId, ct);

    // ------------------------------------------------------------- thay đổi --

    /// <summary>
    /// Xuất kho theo phân bổ đã tính sẵn: trừ từng lô, trừ số dư tổng và ghi một
    /// dòng sổ cái cho mỗi lô.
    ///
    /// Nhận phân bổ từ bên ngoài thay vì tự tính, vì một phần số lượng đến từ
    /// kiện đã quét (lô đã xác định từ trước) và chỉ phần lẻ mới do FIFO quyết.
    /// Gộp hai nguồn đó là việc của người gọi; việc ở đây là ghi cho đúng.
    /// </summary>
    public async Task<IReadOnlyList<InventoryLedgerEntry>> IssueAsync(
        int materialId,
        int warehouseId,
        IReadOnlyList<LotAllocation> allocations,
        string referenceType,
        int referenceId,
        string referenceNo,
        string? note,
        CancellationToken ct = default,
        // Chuyển kho dùng chung đường ghi này, chỉ khác loại bút toán: hàng rời
        // kho nguồn theo đúng cách nó rời kho khi xuất cho phòng ban.
        string transactionType = InventoryTransactionTypes.GoodsIssue)
    {
        RequireTransaction();

        // Kỳ đã đóng thì không ghi thêm vào nữa — chặn ở đây, chỗ duy nhất mọi
        // nghiệp vụ xuất kho đi qua, thay vì rải lời nhắc ở từng service gọi tới.
        await _period.EnsureOpenAsync(_clock.UtcNow, ct);

        var entries = new List<InventoryLedgerEntry>(allocations.Count);

        foreach (var allocation in allocations)
        {
            var affected = await _inventory.ConsumeLotAsync(allocation.LotId, allocation.Quantity, ct);

            if (affected == 0)
            {
                // Giữa lúc tính phân bổ và lúc ghi, có ai đó đã lấy mất hàng của
                // lô này. Dừng cả giao dịch chứ không xuất thiếu.
                throw new BusinessRuleException(
                        ErrorCodes.InsufficientStock,
                        $"Lot {allocation.LotNumber} does not have enough stock ({allocation.Quantity:N0} required) to issue.")
                    .With("lotNumber", allocation.LotNumber)
                    .With("quantity", allocation.Quantity);
            }

            var balanceAfter = await _inventory.ConsumeBalanceAsync(
                materialId, warehouseId, allocation.Quantity, ct);

            var lot = await _inventory.GetLotByIdAsync(allocation.LotId, ct);

            var entry = new InventoryLedgerEntry
            {
                TransactionType = transactionType,
                MaterialId      = materialId,
                WarehouseId     = warehouseId,
                BinId           = lot?.BinId,
                LotId           = allocation.LotId,
                QuantityIn      = 0,
                QuantityOut     = allocation.Quantity,
                BalanceAfter    = balanceAfter,
                UnitCost        = allocation.UnitCost,
                ReferenceType   = referenceType,
                ReferenceId     = referenceId,
                ReferenceNo     = referenceNo,
                UserId          = _currentUser.UserId,
                UserName        = _currentUser.UserName,
                Note            = note,
                CreatedAt       = _clock.UtcNow,
            };

            entry.Id = await _inventory.InsertLedgerAsync(entry, ct);
            entries.Add(entry);
        }

        _logger.LogInformation(
            "Xuất kho {ReferenceNo}: vật tư {MaterialId} tại kho {WarehouseId}, {LotCount} lô, tổng {Quantity}.",
            referenceNo, materialId, warehouseId, allocations.Count, allocations.Sum(a => a.Quantity));

        return entries;
    }

    /// <summary>
    /// Nhận hàng vào kho: tạo lô mới, cộng tồn tổng kèm giá bình quân, và ghi
    /// một dòng sổ cái <c>GoodsReceipt</c> (spec 9.3, 10.2).
    ///
    /// Mỗi lần nhận một dòng đơn sinh đúng một lô, nên FIFO có mốc ngày rõ ràng
    /// cho từng đợt hàng về.
    /// </summary>
    public async Task<(InventoryLot Lot, InventoryLedgerEntry Entry)> ReceiveAsync(
        int materialId,
        int warehouseId,
        int? binId,
        string lotNumber,
        DateOnly receiptDate,
        decimal quantity,
        decimal unitCost,
        string referenceType,
        int referenceId,
        string referenceNo,
        string? note,
        CancellationToken ct = default,
        string transactionType = InventoryTransactionTypes.GoodsReceipt)
    {
        RequireTransaction();

        await _period.EnsureOpenAsync(_clock.UtcNow, ct);

        if (quantity <= 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, "Received quantity must be greater than 0.");
        }

        var lot = new InventoryLot
        {
            LotNumber        = lotNumber,
            MaterialId       = materialId,
            WarehouseId      = warehouseId,
            BinId            = binId,
            ReceiptDate      = receiptDate,
            UnitCost         = unitCost,
            ReceivedQuantity = quantity,
            OnHandQuantity   = quantity,
            Status           = LotStatuses.Active,
        };

        lot.Id = await _inventory.InsertLotAsync(lot, ct);

        var balanceAfter = await _inventory.AddBalanceAsync(
            materialId, warehouseId, quantity, unitCost, ct);

        var entry = new InventoryLedgerEntry
        {
            TransactionType = transactionType,
            MaterialId      = materialId,
            WarehouseId     = warehouseId,
            BinId           = binId,
            LotId           = lot.Id,
            QuantityIn      = quantity,
            QuantityOut     = 0,
            BalanceAfter    = balanceAfter,
            UnitCost        = unitCost,
            ReferenceType   = referenceType,
            ReferenceId     = referenceId,
            ReferenceNo     = referenceNo,
            UserId          = _currentUser.UserId,
            UserName        = _currentUser.UserName,
            Note            = note,
            CreatedAt       = _clock.UtcNow,
        };

        entry.Id = await _inventory.InsertLedgerAsync(entry, ct);

        _logger.LogInformation(
            "Nhập kho {ReferenceNo}: lô {LotNumber}, vật tư {MaterialId} tại kho {WarehouseId}, "
            + "số lượng {Quantity}, tồn sau {BalanceAfter}.",
            referenceNo, lotNumber, materialId, warehouseId, quantity, balanceAfter);

        return (lot, entry);
    }

    private void RequireTransaction()
    {
        if (!_uow.HasActiveTransaction)
        {
            throw new InvalidOperationException(
                "Inventory changes must execute within the caller's active transaction (spec 19.1).");
        }
    }

    // ------------------------------------------------------------------ map --

    private static InventoryBalanceDto ToDto(InventoryBalance b) =>
        new(b.MaterialId, b.MaterialCode ?? string.Empty, b.MaterialName ?? string.Empty,
            b.UomCode ?? string.Empty,
            b.WarehouseId, b.WarehouseCode ?? string.Empty, b.WarehouseName ?? string.Empty,
            b.OnHandQuantity, b.ReservedQuantity, b.InTransitQuantity, b.AvailableQuantity,
            b.MinStockLevel,
            IsBelowMinimum: b.MinStockLevel is not null && b.AvailableQuantity < b.MinStockLevel,
            b.LotCount, b.LastMovementAt);

    private static InventoryLotDto ToDto(InventoryLot l, int fifoRank) =>
        new(l.Id, l.LotNumber, l.MaterialId, l.MaterialCode ?? string.Empty, l.MaterialName ?? string.Empty,
            l.WarehouseCode ?? string.Empty, l.BinCode, l.ReceiptDate, l.UnitCost,
            l.ReceivedQuantity, l.OnHandQuantity, l.ReservedQuantity, l.AvailableQuantity,
            l.Status, fifoRank);

    private static string LedgerLabel(string type) => type switch
    {
        InventoryTransactionTypes.GoodsReceipt => "Goods Receipt",
        InventoryTransactionTypes.GoodsIssue   => "Goods Issue",
        InventoryTransactionTypes.TransferOut  => "Transfer Out",
        InventoryTransactionTypes.TransferIn   => "Transfer In",
        InventoryTransactionTypes.Adjustment   => "Adjustment",
        InventoryTransactionTypes.Reversal     => "Reversal",
        _                                      => type,
    };
}
