namespace MMS.Warehouse.Features.Picking;

/// <summary>
/// Lệnh lấy hàng. Trong transaction, mọi lần đọc đều khóa dòng: quét, hoàn tất
/// và lệnh hủy từ Requisition phải xếp hàng, không được chạy đè lên nhau.
/// </summary>
public interface IPickOrderRepository
{
    Task<PickOrder?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<PickOrder?> GetByNumberAsync(string requestNumber, CancellationToken ct = default);

    Task<int> ChangeFulfillmentStatusAsync(
        int id, string expected, string next, decimal? issuedAmount, DateTime? completedAt,
        string? closingReason, DateTime now, CancellationToken ct = default);

    /// <summary>false nếu lệnh đã có, hoặc đã bị hủy trước khi tới nơi.</summary>
    Task<bool> CreateAsync(IssueRequestApproved approved, CancellationToken ct = default);

    Task CancelAsync(int id, string reason, DateTime now, CancellationToken ct = default);
    Task RememberCancelledAsync(int id, CancellationToken ct = default);
}

public sealed class PickOrderRepository(IUnitOfWork uow, IOutbox outbox) : IPickOrderRepository
{
    private const string Header =
        """
        SELECT o.Id, o.RequestNumber, o.RequesterUserId, o.DepartmentId, o.WarehouseId,
               o.AssignedLeaderUserId, o.BackupLeaderUserId, o.AssignedGpsUserId,
               o.RequestDate, o.RequiredDate, o.Purpose, o.Notes, o.ApprovalStatus, o.FulfillmentStatus,
               o.TotalAmount, o.BudgetAmount, o.IssuedAmount, o.CompletedAt, o.ClosingReason, o.CreatedAt, o.UpdatedAt,
               u.UserName AS RequesterUserName, u.FullName AS RequesterFullName,
               d.Code AS DepartmentCode, d.Name AS DepartmentName,
               w.Code AS WarehouseCode, w.Name AS WarehouseName
        FROM dbo.PickOrders o {0}
        LEFT JOIN dbo.UserReplicas u       ON u.Id = o.RequesterUserId
        LEFT JOIN dbo.DepartmentReplicas d ON d.Id = o.DepartmentId
        LEFT JOIN dbo.WarehouseReplicas w  ON w.Id = o.WarehouseId
        """;

    public Task<PickOrder?> GetByIdAsync(int id, CancellationToken ct = default) =>
        LoadAsync("WHERE o.Id = @id;", new { id }, ct);

    public Task<PickOrder?> GetByNumberAsync(string requestNumber, CancellationToken ct = default) =>
        LoadAsync("WHERE o.RequestNumber = @requestNumber;", new { requestNumber }, ct);

    public async Task<int> ChangeFulfillmentStatusAsync(
        int id, string expected, string next, decimal? issuedAmount, DateTime? completedAt,
        string? closingReason, DateTime now, CancellationToken ct = default)
    {
        var affected = await uow.ExecuteAsync(
            """
            UPDATE dbo.PickOrders
            SET FulfillmentStatus = @next,
                IssuedAmount      = ISNULL(@issuedAmount, IssuedAmount),
                CompletedAt       = ISNULL(@completedAt, CompletedAt),
                ClosingReason     = ISNULL(@closingReason, ClosingReason),
                UpdatedAt         = @now
            WHERE Id = @id AND FulfillmentStatus = @expected AND ApprovalStatus = N'GPSApproved';
            """, new { id, expected, next, issuedAmount, completedAt, closingReason, now }, ct);

        // Hoàn tất có event riêng (GoodsIssued) mang đủ số lượng.
        if (affected == 1 && next != PickOrderFulfillment.Completed)
        {
            await outbox.EnqueueAsync(new PickingProgressChanged(id, next), ct);
        }

        return affected;
    }

    public async Task<bool> CreateAsync(IssueRequestApproved a, CancellationToken ct = default)
    {
        var inserted = await uow.ExecuteAsync(
            """
            INSERT INTO dbo.PickOrders
                (Id, RequestNumber, RequesterUserId, DepartmentId, WarehouseId,
                 AssignedLeaderUserId, BackupLeaderUserId, AssignedGpsUserId,
                 RequestDate, RequiredDate, Purpose, Notes, ApprovalStatus, TotalAmount, BudgetAmount, ApprovedAt)
            SELECT @Id, @RequestNumber, @RequesterUserId, @DepartmentId, @WarehouseId,
                   @AssignedLeaderUserId, @BackupLeaderUserId, @AssignedGpsUserId,
                   @RequestDate, @RequiredDate, @Purpose, @Notes, N'GPSApproved', @TotalAmount, @BudgetAmount, @ApprovedAt
            WHERE NOT EXISTS (SELECT 1 FROM dbo.PickOrders WITH (UPDLOCK, HOLDLOCK) WHERE Id = @Id)
              AND NOT EXISTS (SELECT 1 FROM dbo.CancelledRequests WITH (UPDLOCK, HOLDLOCK) WHERE RequestId = @Id);
            """,
            new
            {
                a.Id, a.RequestNumber, a.RequesterUserId, a.DepartmentId, a.WarehouseId,
                a.AssignedLeaderUserId, a.BackupLeaderUserId, a.AssignedGpsUserId,
                a.RequestDate, a.RequiredDate, a.Purpose, a.Notes, a.TotalAmount, a.BudgetAmount, a.ApprovedAt
            }, ct);

        if (inserted == 0)
        {
            return false;
        }

        foreach (var l in a.Lines)
        {
            await uow.ExecuteAsync(
                """
                INSERT INTO dbo.PickOrderLines
                    (Id, IssueRequestId, LineNumber, MaterialId, WarehouseId, RequestedQuantity, UnitPrice, TotalAmount,
                     RequiredDate, BudgetRequired, PackingRequired, FifoRequired, MasterMaterialSize, Note)
                VALUES (@Id, @RequestId, @LineNumber, @MaterialId, @WarehouseId, @RequestedQuantity, @UnitPrice, @TotalAmount,
                        @RequiredDate, @BudgetRequired, @PackingRequired, @FifoRequired, @MasterMaterialSize, @Note);
                """,
                new
                {
                    l.Id, RequestId = a.Id, l.LineNumber, l.MaterialId, l.WarehouseId, l.RequestedQuantity, l.UnitPrice,
                    l.TotalAmount, l.RequiredDate, l.BudgetRequired, l.PackingRequired, l.FifoRequired,
                    l.MasterMaterialSize, l.Note
                }, ct);
        }

        return true;
    }

    public Task CancelAsync(int id, string reason, DateTime now, CancellationToken ct = default) =>
        uow.ExecuteAsync(
            """
            UPDATE dbo.PickOrders
            SET ApprovalStatus = N'Cancelled', ClosingReason = @reason, UpdatedAt = @now
            WHERE Id = @id;
            """, new { id, reason, now }, ct);

    public Task RememberCancelledAsync(int id, CancellationToken ct = default) =>
        uow.ExecuteAsync("INSERT INTO dbo.CancelledRequests (RequestId) VALUES (@id);", new { id }, ct);

    private async Task<PickOrder?> LoadAsync(string where, object args, CancellationToken ct)
    {
        var hint  = uow.HasActiveTransaction ? "WITH (UPDLOCK, ROWLOCK)" : "";
        var order = await uow.QueryFirstOrDefaultAsync<PickOrder>(
            Header.Replace("{0}", hint) + "\n" + where, args, ct);

        if (order is not null)
        {
            order.Details = (await uow.QueryAsync<PickOrderLine>(
                """
                SELECT l.*, m.MaterialCode, m.MaterialName, un.Code AS UomCode, w.Code AS WarehouseCode
                FROM dbo.PickOrderLines l
                LEFT JOIN dbo.MaterialReplicas m  ON m.Id = l.MaterialId
                LEFT JOIN dbo.UnitReplicas un     ON un.Id = m.UomId
                LEFT JOIN dbo.WarehouseReplicas w ON w.Id = l.WarehouseId
                WHERE l.IssueRequestId = @Id
                ORDER BY l.LineNumber;
                """, new { order.Id }, ct)).ToList();
        }

        return order;
    }
}
