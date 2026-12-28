using System.Data;
using Dapper;

namespace MMS.Procurement.Features.PurchaseOrders;

public sealed class PurchaseOrderRepository : IPurchaseOrderRepository
{
    private readonly IUnitOfWork _uow;

    public PurchaseOrderRepository(IUnitOfWork uow) => _uow = uow;

    // ------------------------------------------------------- đơn mua hàng --

    public async Task<PagedResult<PurchaseOrder>> SearchAsync(
        PagedQuery query, PurchaseOrderFilter filter, CancellationToken ct = default)
    {
        var args = new
        {
            Status          = filter.Status,
            WarehouseId     = filter.WarehouseId,
            CreatedByUserId = filter.CreatedByUserId,
            PoNumber        = filter.PoNumber,
            Supplier        = filter.Supplier,
            CreatedBy       = filter.CreatedBy,
            SortBy          = query.SortBy,
            SortDesc        = query.SortDescending,
            Offset          = query.Offset,
            PageSize        = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Purchasing_Search", args, ct);

        var total   = await grid.ReadSingleAsync<int>();
        var list    = (await grid.ReadAsync<PurchaseOrder>()).ToList();
        var details = await grid.ReadAsync<PurchaseOrderDetail>();

        var byOrder = new Dictionary<int, List<PurchaseOrderDetail>>();
        foreach (var d in details)
        {
            if (!byOrder.TryGetValue(d.PurchaseOrderId, out var bucket))
            {
                bucket = [];
                byOrder[d.PurchaseOrderId] = bucket;
            }
            bucket.Add(d);
        }

        foreach (var order in list)
        {
            order.Details = byOrder.TryGetValue(order.Id, out var lines) ? lines : [];
        }

        return new PagedResult<PurchaseOrder>(list, query.Page, query.PageSize, total);
    }

    public Task<PurchaseOrder?> GetByIdAsync(int id, CancellationToken ct = default) =>
        LoadAsync("dbo.usp_Purchasing_GetById", new { Id = id }, ct);

    public Task<PurchaseOrder?> GetForUpdateAsync(int id, CancellationToken ct = default) =>
        LoadAsync("dbo.usp_Purchasing_GetForUpdate", new { Id = id }, ct);

    public Task<PurchaseOrder?> GetByNumberAsync(string poNumber, CancellationToken ct = default) =>
        LoadAsync("dbo.usp_Purchasing_GetByNumber", new { PONumber = poNumber }, ct);

    private async Task<PurchaseOrder?> LoadAsync(string storedProcedure, object args, CancellationToken ct)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(storedProcedure, args, ct);

        var order = await grid.ReadFirstOrDefaultAsync<PurchaseOrder>();

        if (order is null)
        {
            return null;
        }

        order.Details = (await grid.ReadAsync<PurchaseOrderDetail>()).ToList();
        return order;
    }

    public async Task<string> NextPoNumberAsync(DateTime now, CancellationToken ct = default)
    {
        const string prefix = "PO";
        var periodKey = now.ToString("yyyyMM");

        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D4}";
    }

    public Task<int> InsertAsync(PurchaseOrder order, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_Insert",
            new
            {
                order.PONumber,
                order.SupplierId,
                order.SupplierName,
                order.SupplierCode,
                order.SupplierEmail,
                order.WarehouseId,
                order.BinId,
                order.OrderDate,
                order.ExpectedDate,
                order.Status,
                order.TotalAmount,
                order.Notes,
                order.CreatedByUserId
            }, ct);

    public Task<int> UpdateAsync(PurchaseOrder order, byte[] rowVersion, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_Update",
            new
            {
                order.Id,
                order.SupplierId,
                order.SupplierName,
                order.SupplierCode,
                order.SupplierEmail,
                order.WarehouseId,
                order.BinId,
                order.OrderDate,
                order.ExpectedDate,
                order.Notes,
                order.TotalAmount,
                RowVersion = rowVersion,
            }, ct);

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

    public Task DeleteDetailsAsync(int purchaseOrderId, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync(
            "dbo.usp_Purchasing_DeleteDetails",
            new { PurchaseOrderId = purchaseOrderId }, ct);

    public Task<int> InsertDetailAsync(PurchaseOrderDetail detail, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Purchasing_InsertDetail",
            new
            {
                detail.PurchaseOrderId,
                detail.LineNumber,
                detail.MaterialId,
                detail.OrderedQuantity,
                detail.UnitPrice,
                detail.LineAmount,
                detail.PackingRequired,
                detail.MasterMaterialSize,
                detail.Note
            }, ct);

    // --------------------------------------------------------------- kiện --

    // ------------------------------------------------------------ lần quét --

    // --------------------------------------------------------- phiếu nhận --

    public Task SetPackageCountAsync(int detailId, int count, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            "UPDATE dbo.PurchaseOrderDetails SET PackageCount = @count WHERE Id = @detailId;", new { detailId, count }, ct);

    public Task<int> ApplyReceivedAsync(
        int id, string status, DateTime at, long version, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.PurchaseOrders
            SET WarehouseStatus  = @status,
                WarehouseVersion = @version,
                Status      = CASE WHEN Status IN (N'CancelRequested', N'Cancelled') THEN Status ELSE @status END,
                CompletedAt = CASE WHEN @status = N'Completed' THEN @at ELSE CompletedAt END,
                UpdatedAt   = SYSUTCDATETIME()
            WHERE Id = @id AND WarehouseVersion < @version;
            """, new { id, status, at, version }, ct);

    public Task SetLineReceivedAsync(int orderId, PurchaseOrderLineReceived line, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.PurchaseOrderDetails
            SET ReceivedQuantity = @ReceivedQuantity, PackageCount = @PackageCount, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @LineId AND PurchaseOrderId = @orderId;
            """, new { line.LineId, line.ReceivedQuantity, line.PackageCount, orderId }, ct);

    public Task RejectCancellationAsync(int id, string? because, CancellationToken ct = default) =>
        _uow.ExecuteAsync(
            """
            UPDATE dbo.PurchaseOrders
            SET Status = COALESCE(WarehouseStatus, N'Sent'), CancelReason = NULL, CancelRejectedBecause = @because,
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @id AND Status = N'CancelRequested';
            """, new { id, because }, ct);
}
