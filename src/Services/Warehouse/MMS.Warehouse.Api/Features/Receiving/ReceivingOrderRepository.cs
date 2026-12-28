using System.Data;
using Dapper;

namespace MMS.Warehouse.Features.Receiving;

public sealed class ReceivingOrderRepository : IReceivingOrderRepository
{
    private readonly IUnitOfWork _uow;

    public ReceivingOrderRepository(IUnitOfWork uow) => _uow = uow;

    // ------------------------------------------------------- đơn mua hàng --

    public Task<ReceivingOrder?> GetByIdAsync(int id, CancellationToken ct = default) =>
        LoadAsync("dbo.usp_Purchasing_GetById", new { Id = id }, ct);

    public Task<ReceivingOrder?> GetForUpdateAsync(int id, CancellationToken ct = default) =>
        LoadAsync("dbo.usp_Purchasing_GetForUpdate", new { Id = id }, ct);

    public Task<ReceivingOrder?> GetByNumberAsync(string poNumber, CancellationToken ct = default) =>
        LoadAsync("dbo.usp_Purchasing_GetByNumber", new { PONumber = poNumber }, ct);

    private async Task<ReceivingOrder?> LoadAsync(string storedProcedure, object args, CancellationToken ct)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(storedProcedure, args, ct);

        var order = await grid.ReadFirstOrDefaultAsync<ReceivingOrder>();

        if (order is null)
        {
            return null;
        }

        order.Details = (await grid.ReadAsync<ReceivingOrderLine>()).ToList();
        return order;
    }

    public Task<int> ChangeStatusAsync(
        int purchaseOrderId, string fromStatus, string toStatus, DateTime now,
        string? cancelReason, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_ChangeStatus",
            new
            {
                PurchaseOrderId = purchaseOrderId,
                FromStatus      = fromStatus,
                ToStatus        = toStatus,
                Now             = now,
                CancelReason    = cancelReason
            }, ct);

    public Task<ReceivingOrderLine?> GetDetailForUpdateAsync(int detailId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<ReceivingOrderLine>(
            "dbo.usp_Purchasing_GetDetailForUpdate", new { DetailId = detailId }, ct);

    public Task<int> AddReceivedQuantityAsync(int detailId, decimal quantity, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_AddReceivedQuantity",
            new { DetailId = detailId, Quantity = quantity }, ct);

    public Task<int> SetLineShortageReasonAsync(
        int purchaseOrderDetailId, int? shortageReasonId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PurchaseOrderDetails_SetShortageReason",
            new { Id = purchaseOrderDetailId, ShortageReasonId = shortageReasonId }, ct);

    // --------------------------------------------------------------- kiện --

    public Task<int> InsertPackageAsync(Package package, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_InsertPackage",
            new
            {
                package.PackageNumber,
                package.MaterialId,
                package.WarehouseId,
                package.BinId,
                package.Quantity,
                package.Status,
                package.PurchaseOrderId
            }, ct);

    public async Task<IReadOnlyList<Package>> GetPackagesByOrderAsync(
        int purchaseOrderId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<Package>(
            "dbo.usp_Purchasing_GetPackagesByOrder",
            new { PurchaseOrderId = purchaseOrderId }, ct)];

    public Task<int> ReceivePackageAsync(
        int packageId, int lotId, int? binId, DateTime receivedAt, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_ReceivePackage",
            new { PackageId = packageId, LotId = lotId, BinId = binId, ReceivedAt = receivedAt }, ct);

    // ------------------------------------------------------------ lần quét --

    public Task<ReceivingScan?> GetScanByScanIdAsync(Guid scanId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<ReceivingScan>(
            "dbo.usp_Purchasing_GetScanByScanId", new { ScanId = scanId }, ct);

    public Task<ReceivingScan?> GetActiveScanForPackageAsync(int packageId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<ReceivingScan>(
            "dbo.usp_Purchasing_GetActiveScanForPackage", new { PackageId = packageId }, ct);

    public Task<int> InsertScanAsync(ReceivingScan scan, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_InsertScan",
            new
            {
                scan.PurchaseOrderId,
                scan.PurchaseOrderDetailId,
                scan.ScanId,
                scan.ScanType,
                scan.PackageId,
                scan.MaterialId,
                scan.Quantity,
                scan.ScannedByUserId,
                scan.DeviceId,
                scan.ClientScannedAt,
                scan.Note
            }, ct);

    public async Task<IReadOnlyList<ReceivingScan>> GetScansAsync(
        int purchaseOrderId, bool includeVoided, bool pendingOnly, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<ReceivingScan>(
            "dbo.usp_Purchasing_GetScans",
            new
            {
                PurchaseOrderId = purchaseOrderId,
                IncludeVoided   = includeVoided,
                PendingOnly     = pendingOnly,
            }, ct)];

    public Task<int> VoidScanAsync(
        int scanId, int voidedByUserId, string reason, DateTime voidedAt, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_VoidScan",
            new { ScanId = scanId, VoidedByUserId = voidedByUserId, Reason = reason, VoidedAt = voidedAt }, ct);

    public Task<int> PostScansAsync(
        int purchaseOrderId, int goodsReceiptId, IReadOnlyCollection<int> scanIds,
        CancellationToken ct = default)
    {
        var table = new DataTable();
        table.Columns.Add("Id", typeof(int));

        foreach (var id in scanIds)
        {
            table.Rows.Add(id);
        }

        return _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_PostScans",
            new
            {
                PurchaseOrderId = purchaseOrderId,
                GoodsReceiptId  = goodsReceiptId,
                ScanIds         = table.AsTableValuedParameter("dbo.IntIdList"),
            }, ct);
    }

    // --------------------------------------------------------- phiếu nhận --

    public async Task<string> NextReceiptNumberAsync(DateTime now, CancellationToken ct = default)
    {
        const string prefix = "GR";
        var periodKey = now.ToString("yyyyMM");

        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D4}";
    }

    public Task<int> InsertReceiptAsync(GoodsReceipt receipt, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_InsertReceipt",
            new
            {
                receipt.ReceiptNumber,
                receipt.PurchaseOrderId,
                receipt.WarehouseId,
                receipt.BinId,
                receipt.ReceivedByUserId,
                receipt.ReceivedAt,
                receipt.ReceiptDate,
                receipt.TotalQuantity,
                receipt.TotalAmount,
                receipt.Notes,
                receipt.DeviceId
            }, ct);

    public Task<int> InsertReceiptDetailAsync(GoodsReceiptDetail detail, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_InsertReceiptDetail",
            new
            {
                detail.GoodsReceiptId,
                detail.PurchaseOrderDetailId,
                detail.MaterialId,
                detail.LotId,
                detail.Quantity,
                detail.UnitCost,
                detail.LineAmount
            }, ct);

    public Task UpdateReceiptTotalsAsync(
        int receiptId, decimal totalQuantity, decimal totalAmount, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync(
            "dbo.usp_Purchasing_UpdateReceiptTotals",
            new { ReceiptId = receiptId, TotalQuantity = totalQuantity, TotalAmount = totalAmount }, ct);

    public async Task<IReadOnlyList<GoodsReceipt>> GetReceiptsByOrderAsync(
        int purchaseOrderId, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Purchasing_GetReceiptsByOrder",
            new { PurchaseOrderId = purchaseOrderId }, ct);

        var receipts = (await grid.ReadAsync<GoodsReceipt>()).ToList();
        var details  = await grid.ReadAsync<GoodsReceiptDetail>();

        var byReceipt = new Dictionary<int, List<GoodsReceiptDetail>>();
        foreach (var d in details)
        {
            if (!byReceipt.TryGetValue(d.GoodsReceiptId, out var bucket))
            {
                bucket = [];
                byReceipt[d.GoodsReceiptId] = bucket;
            }
            bucket.Add(d);
        }

        foreach (var receipt in receipts)
        {
            receipt.Details = byReceipt.TryGetValue(receipt.Id, out var lines) ? lines : [];
        }

        return receipts;
    }

    public async Task<ReceivingBoardData> GetReceivingBoardDataAsync(
        int purchaseOrderId, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Purchasing_GetReceivingBoardData",
            new { PurchaseOrderId = purchaseOrderId }, ct);

        var metrics  = (await grid.ReadAsync<ReceivingLineMetric>()).ToList();
        var pending  = (await grid.ReadAsync<ReceivingScan>()).ToList();
        var receipts = (await grid.ReadAsync<GoodsReceipt>()).ToList();
        var details  = await grid.ReadAsync<GoodsReceiptDetail>();

        var byReceipt = new Dictionary<int, List<GoodsReceiptDetail>>();
        foreach (var d in details)
        {
            if (!byReceipt.TryGetValue(d.GoodsReceiptId, out var bucket))
            {
                bucket = [];
                byReceipt[d.GoodsReceiptId] = bucket;
            }
            bucket.Add(d);
        }

        foreach (var receipt in receipts)
        {
            receipt.Details = byReceipt.TryGetValue(receipt.Id, out var lines) ? lines : [];
        }

        return new ReceivingBoardData(metrics, pending, receipts);
    }

    public async Task<IReadOnlyList<PendingReceivingOrderDto>> GetPendingReceivingOrdersAsync(
        int? warehouseId, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<PendingOrderRow>(
            "dbo.usp_Receiving_GetPendingOrders", new { WarehouseId = warehouseId }, ct);

        return rows.Select(r => new PendingReceivingOrderDto(
            r.PurchaseOrderId,
            r.PONumber,
            r.SupplierName,
            r.SupplierCode,
            r.WarehouseId,
            r.WarehouseCode,
            r.WarehouseName,
            r.OrderDate,
            r.ExpectedDate,
            r.Status,
            ReceivingOrderStatuses.Label(r.Status),
            r.TotalAmount,
            r.OrderedQuantity,
            r.ReceivedQuantity,
            r.OrderedQuantity > 0 ? Math.Round(r.ReceivedQuantity / r.OrderedQuantity * 100m, 1) : 0m,
            r.LineCount,
            r.ExpectedPackageCount)).ToList();
    }

    public async Task<GoodsReceiptSearchResultDto> SearchReceiptsAsync(
        PagedQuery query, GoodsReceiptFilter filter, CancellationToken ct = default)
    {
        var args = new
        {
            WarehouseId = filter.WarehouseId,
            SupplierId  = filter.SupplierId,
            FromUtc     = filter.FromUtc,
            ToUtc       = filter.ToUtc,
            Receipt     = filter.Receipt,
            PoNumber    = filter.PoNumber,
            Supplier    = filter.Supplier,
            ReceivedBy  = filter.ReceivedBy,
            Offset      = query.Offset,
            PageSize    = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Receiving_SearchReceipts", args, ct);

        var kpiRow = await grid.ReadFirstOrDefaultAsync<ReceiptKpiRow>() ?? new ReceiptKpiRow();
        var total  = await grid.ReadSingleAsync<int>();
        var items  = (await grid.ReadAsync<ReceiptListRow>()).Select(r => new GoodsReceiptListItemDto(
            r.Id, r.ReceiptNumber, r.PurchaseOrderId, r.PONumber, r.SupplierName, r.SupplierCode,
            r.WarehouseId, r.WarehouseCode, r.WarehouseName, r.BinCode,
            r.ReceiptDate, r.ReceivedAt, r.ReceivedByFullName,
            r.TotalQuantity, r.TotalAmount, r.Notes, r.LineCount, r.PackageCount)).ToList();

        return new GoodsReceiptSearchResultDto(
            new GoodsReceiptKpiDto(kpiRow.ReceiptCount, kpiRow.TotalQuantity, kpiRow.TotalAmount, kpiRow.PendingPoCount),
            new PagedResult<GoodsReceiptListItemDto>(items, query.Page, query.PageSize, total));
    }

    public async Task<GoodsReceiptDetailDto?> GetReceiptDetailAsync(int id, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Receiving_GetReceiptById", new { Id = id }, ct);

        var header = await grid.ReadFirstOrDefaultAsync<ReceiptDetailHeaderRow>();
        if (header is null)
        {
            return null;
        }

        var lines = (await grid.ReadAsync<ReceiptDetailLineRow>()).Select(d => new GoodsReceiptDetailLineDto(
            d.Id, d.PurchaseOrderDetailId, d.MaterialId, d.MaterialCode, d.MaterialName, d.UomCode,
            d.LotId, d.LotNumber, d.Quantity, d.UnitCost, d.LineAmount,
            d.OrderedQuantity, d.CumulativeReceivedQuantity)).ToList();

        var scans = (await grid.ReadAsync<ReceiptScanRow>()).Select(s => new GoodsReceiptScanItemDto(
            s.Id, s.ScanType, s.PackageNumber, s.MaterialCode, s.MaterialName,
            s.Quantity, s.ScannedByFullName, s.CreatedAt)).ToList();

        return new GoodsReceiptDetailDto(
            header.Id, header.ReceiptNumber, header.PurchaseOrderId, header.PONumber,
            header.SupplierName, header.SupplierCode, header.SupplierEmail,
            header.OrderDate, header.ExpectedDate,
            header.WarehouseId, header.WarehouseCode, header.WarehouseName, header.BinCode,
            header.ReceiptDate, header.ReceivedAt, header.ReceivedByFullName,
            header.TotalQuantity, header.TotalAmount, header.Notes,
            lines, scans);
    }

    private sealed class PendingOrderRow
    {
        public int      PurchaseOrderId { get; set; }
        public string   PONumber { get; set; } = string.Empty;
        public string   SupplierName { get; set; } = string.Empty;
        public string?  SupplierCode { get; set; }
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public DateOnly OrderDate { get; set; }
        public DateOnly? ExpectedDate { get; set; }
        public string   Status { get; set; } = string.Empty;
        public decimal  TotalAmount { get; set; }
        public decimal  OrderedQuantity { get; set; }
        public decimal  ReceivedQuantity { get; set; }
        public int      LineCount { get; set; }
        public int      ExpectedPackageCount { get; set; }
    }

    private sealed class ReceiptKpiRow
    {
        public int     ReceiptCount { get; set; }
        public decimal TotalQuantity { get; set; }
        public decimal TotalAmount { get; set; }
        public int     PendingPoCount { get; set; }
    }

    private sealed class ReceiptListRow
    {
        public int      Id { get; set; }
        public string   ReceiptNumber { get; set; } = string.Empty;
        public int      PurchaseOrderId { get; set; }
        public string   PONumber { get; set; } = string.Empty;
        public string   SupplierName { get; set; } = string.Empty;
        public string?  SupplierCode { get; set; }
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public string?  BinCode { get; set; }
        public DateOnly ReceiptDate { get; set; }
        public DateTime ReceivedAt { get; set; }
        public string   ReceivedByFullName { get; set; } = string.Empty;
        public decimal  TotalQuantity { get; set; }
        public decimal  TotalAmount { get; set; }
        public string?  Notes { get; set; }
        public int      LineCount { get; set; }
        public int      PackageCount { get; set; }
    }

    private sealed class ReceiptDetailHeaderRow
    {
        public int      Id { get; set; }
        public string   ReceiptNumber { get; set; } = string.Empty;
        public int      PurchaseOrderId { get; set; }
        public string   PONumber { get; set; } = string.Empty;
        public string   SupplierName { get; set; } = string.Empty;
        public string?  SupplierCode { get; set; }
        public string?  SupplierEmail { get; set; }
        public DateOnly OrderDate { get; set; }
        public DateOnly? ExpectedDate { get; set; }
        public int      WarehouseId { get; set; }
        public string   WarehouseCode { get; set; } = string.Empty;
        public string   WarehouseName { get; set; } = string.Empty;
        public string?  BinCode { get; set; }
        public DateOnly ReceiptDate { get; set; }
        public DateTime ReceivedAt { get; set; }
        public string   ReceivedByFullName { get; set; } = string.Empty;
        public decimal  TotalQuantity { get; set; }
        public decimal  TotalAmount { get; set; }
        public string?  Notes { get; set; }
    }

    private sealed class ReceiptDetailLineRow
    {
        public int     Id { get; set; }
        public int     PurchaseOrderDetailId { get; set; }
        public int     MaterialId { get; set; }
        public string  MaterialCode { get; set; } = string.Empty;
        public string  MaterialName { get; set; } = string.Empty;
        public string  UomCode { get; set; } = string.Empty;
        public int     LotId { get; set; }
        public string  LotNumber { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal UnitCost { get; set; }
        public decimal LineAmount { get; set; }
        public decimal OrderedQuantity { get; set; }
        public decimal CumulativeReceivedQuantity { get; set; }
    }

    private sealed class ReceiptScanRow
    {
        public int      Id { get; set; }
        public string   ScanType { get; set; } = string.Empty;
        public string?  PackageNumber { get; set; }
        public string   MaterialCode { get; set; } = string.Empty;
        public string   MaterialName { get; set; } = string.Empty;
        public decimal  Quantity { get; set; }
        public string   ScannedByFullName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
