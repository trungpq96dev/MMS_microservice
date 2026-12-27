namespace MMS.Warehousing;

public sealed class InventoryRepository : IInventoryRepository
{
    private readonly IUnitOfWork _uow;

    public InventoryRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<InventoryBalance>> SearchBalancesAsync(
        PagedQuery query, int? materialId, int? warehouseId, bool belowMinOnly, CancellationToken ct = default)
    {
        var parameters = new
        {
            MaterialId   = materialId,
            WarehouseId  = warehouseId,
            BelowMinOnly = belowMinOnly,
            Search       = query.Search,
            SortBy       = query.SortBy,
            SortDesc     = query.SortDescending,
            Offset       = query.Offset,
            PageSize     = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Inventory_SearchBalances", parameters, ct);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<InventoryBalance>()).ToList();

        return new PagedResult<InventoryBalance>(items, query.Page, query.PageSize, total);
    }

    public Task<InventoryBalance?> GetBalanceAsync(int materialId, int warehouseId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<InventoryBalance>(
            "dbo.usp_Inventory_GetBalance",
            new { MaterialId = materialId, WarehouseId = warehouseId }, ct);

    public async Task<IReadOnlyList<InventoryLot>> GetLotsAsync(
        int materialId, int warehouseId, bool onlyAvailable, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<InventoryLot>(
            "dbo.usp_Inventory_GetLots",
            new { MaterialId = materialId, WarehouseId = warehouseId, OnlyAvailable = onlyAvailable }, ct)];

    public async Task<IReadOnlyList<LotStock>> GetLotStockForUpdateAsync(
        int materialId, int warehouseId, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<LotStockRow>(
            "dbo.usp_Inventory_GetLotStockForUpdate",
            new { MaterialId = materialId, WarehouseId = warehouseId }, ct);

        return [.. rows.Select(r => new LotStock(
            r.LotId, r.LotNumber, r.ReceiptDate, r.AvailableQuantity, r.UnitCost,
            r.ExpiryDate, string.IsNullOrWhiteSpace(r.PickingStrategy) ? "FIFO" : r.PickingStrategy))];
    }

    public Task<InventoryLot?> GetLotByIdAsync(int lotId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<InventoryLot>(
            "dbo.usp_Inventory_GetLotById", new { LotId = lotId }, ct);

    public Task<int> ConsumeLotAsync(int lotId, decimal quantity, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Inventory_ConsumeLot", new { LotId = lotId, Quantity = quantity }, ct);

    public Task<int> InsertLotAsync(InventoryLot lot, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Inventory_InsertLot",
            new
            {
                lot.LotNumber,
                lot.MaterialId,
                lot.WarehouseId,
                lot.BinId,
                lot.ReceiptDate,
                lot.UnitCost,
                lot.ReceivedQuantity,
                lot.OnHandQuantity,
                lot.Status
            }, ct);

    public async Task<decimal> AddBalanceAsync(
        int materialId, int warehouseId, decimal quantity, decimal unitCost,
        CancellationToken ct = default)
    {
        var onHand = await _uow.QueryFirstOrDefaultSpAsync<decimal?>(
            "dbo.usp_Inventory_AddBalance",
            new { MaterialId = materialId, WarehouseId = warehouseId, Quantity = quantity, UnitCost = unitCost }, ct);

        return onHand ?? throw new InvalidOperationException(
            $"Unable to add stock balance for material {materialId} at warehouse {warehouseId}.");
    }

    public async Task<decimal> ConsumeBalanceAsync(
        int materialId, int warehouseId, decimal quantity, CancellationToken ct = default)
    {
        var balance = await _uow.QueryFirstOrDefaultSpAsync<decimal?>(
            "dbo.usp_Inventory_ConsumeBalance",
            new { MaterialId = materialId, WarehouseId = warehouseId, Quantity = quantity }, ct);

        return balance ?? throw new InvalidOperationException(
            $"Unable to deduct stock balance for material {materialId} at warehouse {warehouseId}: insufficient stock or missing balance record.");
    }

    public Task<long> InsertLedgerAsync(InventoryLedgerEntry entry, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<long>(
            "dbo.usp_Inventory_InsertLedger",
            new
            {
                entry.TransactionType,
                entry.MaterialId,
                entry.WarehouseId,
                entry.BinId,
                entry.LotId,
                entry.QuantityIn,
                entry.QuantityOut,
                entry.BalanceAfter,
                entry.UnitCost,
                entry.ReferenceType,
                entry.ReferenceId,
                entry.ReferenceNo,
                entry.UserId,
                entry.UserName,
                entry.Note,
                entry.CreatedAt
            }, ct);

    public async Task<PagedResult<InventoryLedgerEntry>> SearchLedgerAsync(
        PagedQuery query, int? materialId, int? warehouseId, string? transactionType, CancellationToken ct = default)
    {
        var args = new
        {
            MaterialId      = materialId,
            WarehouseId     = warehouseId,
            TransactionType = transactionType,
            Offset          = query.Offset,
            PageSize        = query.PageSize
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Inventory_SearchLedger", args, ct);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<InventoryLedgerEntry>()).ToList();

        return new PagedResult<InventoryLedgerEntry>(items, query.Page, query.PageSize, total);
    }

    public Task<int> AddInTransitAsync(
        int materialId, int warehouseId, decimal delta, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Inventory_AddInTransit",
            new { MaterialId = materialId, WarehouseId = warehouseId, Delta = delta }, ct);

    public async Task<IReadOnlyList<BinStockRow>> GetStockByBinAsync(
        int? warehouseId, int? materialId, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<BinStockRow>(
            "dbo.usp_Inventory_GetStockByBin",
            new { WarehouseId = warehouseId, MaterialId = materialId }, ct)).ToList();

    public async Task<IReadOnlyList<InventoryReconciliationRow>> ReconcileAsync(
        int? warehouseId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<InventoryReconciliationRow>(
            "dbo.usp_Inventory_Reconcile", new { WarehouseId = warehouseId }, ct)];

    public async Task<OutboundStockSnapshot> GetOutboundStockAsync(
        PagedQuery query, StockMovementFilter filter, CancellationToken ct = default)
    {
        var args = new
        {
            WarehouseId     = filter.WarehouseId,
            TransactionType = filter.TransactionType,
            FromUtc         = filter.FromUtc,
            ToUtc           = filter.ToUtc,
            Material        = filter.Material,
            Document        = filter.Document,
            IssueNote       = filter.IssueNote,
            IssueRequest = filter.IssueRequest,
            Department      = filter.Department,
            Offset          = query.Offset,
            PageSize        = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Inventory_GetOutboundStock", args, ct);

        var kpiRow      = await grid.ReadFirstOrDefaultAsync<KpiRow>() ?? new KpiRow();
        var summaries   = (await grid.ReadAsync<SummaryRow>()).Select(ToSummaryDto).ToList();
        var ledgerTotal = await grid.ReadSingleAsync<int>();
        var ledgerItems = (await grid.ReadAsync<InventoryLedgerEntry>()).ToList();
        var issues      = (await grid.ReadAsync<IssueRow>()).Select(i => new OutboundIssueRowDto(
            i.Id, i.TransactionNumber, i.IssueRequestId, i.RequestNumber,
            i.DepartmentCode, i.DepartmentName, i.WarehouseCode, i.IssuedByName,
            i.TransactionDate, i.TotalQuantity, i.TotalAmount,
            i.IsShortClosed, i.ClosingReason, i.LineCount)).ToList();

        return new OutboundStockSnapshot(
            new StockMovementKpiDto(kpiRow.DocumentCount, kpiRow.TotalQuantity, kpiRow.TotalAmount, kpiRow.SecondaryPackageCount),
            summaries,
            new PagedResult<InventoryLedgerEntry>(ledgerItems, query.Page, query.PageSize, ledgerTotal),
            issues);
    }

    public async Task<OutboundDailyMatrixSnapshot> GetOutboundDailyMatrixAsync(
        DateTime fromUtc, DateTime toUtc, int tzOffsetMinutes,
        int? warehouseId, string? transactionType, string? material,
        CancellationToken ct = default)
    {
        var args = new
        {
            FromUtc         = fromUtc,
            ToUtc           = toUtc,
            TzOffsetMinutes = tzOffsetMinutes,
            WarehouseId     = warehouseId,
            TransactionType = transactionType,
            Material        = material,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Inventory_GetOutboundDailyMatrix", args, ct);

        var rows      = (await grid.ReadAsync<OutboundDailyBaseRow>()).ToList();
        var movements = (await grid.ReadAsync<OutboundDailyMoveRow>()).ToList();

        return new OutboundDailyMatrixSnapshot(rows, movements);
    }

    public async Task<InboundDailyMatrixSnapshot> GetInboundDailyMatrixAsync(
        DateTime fromUtc, DateTime toUtc, int tzOffsetMinutes,
        int? warehouseId, string? transactionType, string? material,
        CancellationToken ct = default)
    {
        var args = new
        {
            FromUtc         = fromUtc,
            ToUtc           = toUtc,
            TzOffsetMinutes = tzOffsetMinutes,
            WarehouseId     = warehouseId,
            TransactionType = transactionType,
            Material        = material,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Inventory_GetInboundDailyMatrix", args, ct);

        var rows      = (await grid.ReadAsync<OutboundDailyBaseRow>()).ToList();
        var movements = (await grid.ReadAsync<InboundDailyMoveRow>()).ToList();

        return new InboundDailyMatrixSnapshot(rows, movements);
    }

    public async Task<InventoryDailyReconSnapshot> GetDailyReconciliationAsync(
        DateTime fromUtc, DateTime toUtc, int tzOffsetMinutes,
        int? warehouseId, string? material,
        CancellationToken ct = default)
    {
        var args = new
        {
            FromUtc         = fromUtc,
            ToUtc           = toUtc,
            TzOffsetMinutes = tzOffsetMinutes,
            WarehouseId     = warehouseId,
            Material        = material,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Inventory_GetDailyReconciliation", args, ct);

        var rows      = (await grid.ReadAsync<OutboundDailyBaseRow>()).ToList();
        var movements = (await grid.ReadAsync<InventoryDailyReconMoveRow>()).ToList();

        return new InventoryDailyReconSnapshot(rows, movements);
    }

    private static StockMovementSummaryRowDto ToSummaryDto(SummaryRow r) => new(
        r.MaterialId, r.MaterialCode, r.MaterialName, r.UomCode,
        r.WarehouseId, r.WarehouseCode, r.WarehouseName,
        r.PrimaryQuantity, r.TransferQuantity, r.TotalQuantity, r.TotalAmount,
        r.MovementCount, r.CurrentOnHand, r.LastMovementAt);

    private sealed class KpiRow
    {
        public int     DocumentCount { get; set; }
        public decimal TotalQuantity { get; set; }
        public decimal TotalAmount { get; set; }
        public int     SecondaryPackageCount { get; set; }
    }

    private sealed class SummaryRow
    {
        public int      MaterialId { get; set; }
        public string   MaterialCode { get; set; } = string.Empty;
        public string   MaterialName { get; set; } = string.Empty;
        public string   UomCode { get; set; } = string.Empty;
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public decimal  PrimaryQuantity { get; set; }
        public decimal  TransferQuantity { get; set; }
        public decimal  TotalQuantity { get; set; }
        public decimal  TotalAmount { get; set; }
        public int      MovementCount { get; set; }
        public decimal  CurrentOnHand { get; set; }
        public DateTime LastMovementAt { get; set; }
    }

    private sealed class ReceiptRow
    {
        public int      Id { get; set; }
        public string   ReceiptNumber { get; set; } = string.Empty;
        public int      PurchaseOrderId { get; set; }
        public string   PONumber { get; set; } = string.Empty;
        public string   SupplierName { get; set; } = string.Empty;
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   ReceivedByName { get; set; } = string.Empty;
        public DateOnly ReceiptDate { get; set; }
        public DateTime ReceivedAt { get; set; }
        public decimal  TotalQuantity { get; set; }
        public decimal  TotalAmount { get; set; }
        public int      LineCount { get; set; }
    }

    private sealed class ExpectedPackageRow
    {
        public int      Id { get; set; }
        public string   PackageNumber { get; set; } = string.Empty;
        public string   MaterialCode { get; set; } = string.Empty;
        public string   MaterialName { get; set; } = string.Empty;
        public string   UomCode { get; set; } = string.Empty;
        public string   WarehouseCode { get; set; } = string.Empty;
        public decimal  Quantity { get; set; }
        public int?     PurchaseOrderId { get; set; }
        public string?  PONumber { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    private sealed class IssueRow
    {
        public int      Id { get; set; }
        public string   TransactionNumber { get; set; } = string.Empty;
        public int      IssueRequestId { get; set; }
        public string   RequestNumber { get; set; } = string.Empty;
        public string   DepartmentCode { get; set; } = string.Empty;
        public string   DepartmentName { get; set; } = string.Empty;
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   IssuedByName { get; set; } = string.Empty;
        public DateTime TransactionDate { get; set; }
        public decimal  TotalQuantity { get; set; }
        public decimal  TotalAmount { get; set; }
        public bool     IsShortClosed { get; set; }
        public string?  ClosingReason { get; set; }
        public int      LineCount { get; set; }
    }

    /// <summary>Dapper không map thẳng vào record struct nên đi qua lớp trung gian.</summary>
    private sealed class LotStockRow
    {
        public int       LotId { get; set; }
        public string    LotNumber { get; set; } = string.Empty;
        public DateOnly  ReceiptDate { get; set; }
        public decimal   AvailableQuantity { get; set; }
        public decimal   UnitCost { get; set; }
        public DateOnly? ExpiryDate { get; set; }
        public string?   PickingStrategy { get; set; }
    }
}
