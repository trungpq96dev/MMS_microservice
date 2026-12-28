using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Dashboard;

/// <summary>Phần số liệu của service này trên trang tổng quan; chỉ Reporting gọi.</summary>
[ApiController]
[Authorize]
[Route("internal/dashboard")]
public sealed class InternalDashboardController(IUnitOfWork uow) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<WarehouseDashboardSlice>> GetAsync(
        [FromQuery] int days, [FromQuery] int listSize, [FromQuery] DateTime fromUtc, CancellationToken cancellationToken)
    {
        await using var grid = await uow.QueryMultipleAsync(
            """
            DECLARE @WindowStart DATETIME2(3) = DATEADD(DAY, -@days, SYSUTCDATETIME());

            SELECT
                (SELECT COUNT(1) FROM dbo.MaterialReplicas WHERE IsActive = 1) AS ActiveMaterials,
                inv.StockedMaterialCount, inv.InventoryQuantity, inv.InventoryValue,
                (SELECT COUNT(1) FROM dbo.PickingSessions WHERE ReleasedAt IS NULL) AS ActivePickingCount,
                (SELECT COUNT(1) FROM dbo.MaterialReplicas m JOIN dbo.InventoryBalances b ON b.MaterialId = m.Id
                 WHERE m.IsActive = 1 AND m.MinStockLevel > 0 AND b.OnHandQuantity < m.MinStockLevel) AS LowStockCount,
                delta.NetQtyDelta, delta.NetValueDelta,
                (SELECT COUNT(1) FROM dbo.ReconciliationResults rr
                 JOIN dbo.SAPImportBatches sb ON sb.Id = rr.SAPImportBatchId AND sb.LastRunNumber = rr.RunNumber
                 WHERE rr.WithinTolerance = 0 AND rr.IsResolved = 0) AS UnresolvedSapDiffsCount,
                (SELECT COUNT(1) FROM dbo.SAPImportBatches
                 WHERE Status = N'Rejected' AND ImportedAt >= DATEADD(DAY, -30, SYSUTCDATETIME())) AS RejectedSapBatchesCount,
                (SELECT MAX(ImportedAt) FROM dbo.SAPImportBatches WHERE Status = N'Rejected' OR ErrorRows > 0) AS LatestSapIssueAt
            FROM (
                SELECT COUNT(DISTINCT CASE WHEN b.OnHandQuantity > 0 THEN b.MaterialId END) AS StockedMaterialCount,
                       ISNULL(SUM(b.OnHandQuantity), 0) AS InventoryQuantity,
                       ISNULL(SUM(b.OnHandQuantity * ISNULL(b.AverageCost, m.StandardPrice)), 0) AS InventoryValue
                FROM dbo.InventoryBalances b JOIN dbo.MaterialReplicas m ON m.Id = b.MaterialId
            ) inv
            CROSS JOIN (
                SELECT ISNULL(SUM(l.QuantityIn - l.QuantityOut), 0) AS NetQtyDelta,
                       ISNULL(SUM((l.QuantityIn - l.QuantityOut) * ISNULL(l.UnitCost, m.StandardPrice)), 0) AS NetValueDelta
                FROM dbo.InventoryLedger l JOIN dbo.MaterialReplicas m ON m.Id = l.MaterialId
                WHERE l.CreatedAt >= @WindowStart AND l.ReferenceType <> N'Seed'
            ) delta;

            SELECT TOP (10) m.Id AS MaterialId, m.MaterialCode, m.MaterialName, u.Code AS UomCode, w.Code AS WarehouseCode,
                   b.OnHandQuantity, m.MinStockLevel, m.MinStockLevel - b.OnHandQuantity AS ShortfallQuantity
            FROM dbo.MaterialReplicas m
            JOIN dbo.InventoryBalances b ON b.MaterialId = m.Id
            JOIN dbo.UnitReplicas u      ON u.Id = m.UomId
            JOIN dbo.WarehouseReplicas w ON w.Id = b.WarehouseId
            WHERE m.IsActive = 1 AND m.MinStockLevel > 0 AND b.OnHandQuantity < m.MinStockLevel
            ORDER BY m.MinStockLevel - b.OnHandQuantity DESC, m.MaterialCode;

            SELECT YEAR(CreatedAt) AS [Year], MONTH(CreatedAt) AS [Month],
                   ISNULL(SUM(QuantityIn), 0) AS ReceivedQuantity, ISNULL(SUM(QuantityOut), 0) AS IssuedQuantity
            FROM dbo.InventoryLedger
            WHERE CreatedAt >= @fromUtc AND ReferenceType <> N'Seed'
            GROUP BY YEAR(CreatedAt), MONTH(CreatedAt)
            ORDER BY [Year], [Month];

            SELECT TOP (@listSize) o.Id AS EntityId, o.RequestNumber AS Number, o.Purpose AS Title, s.ExpiresAt,
                   u.FullName AS ActorName, s.ClaimedAt AS At
            FROM dbo.PickingSessions s
            JOIN dbo.PickOrders o   ON o.Id = s.IssueRequestId
            JOIN dbo.UserReplicas u ON u.Id = s.ClaimedByUserId
            WHERE s.ReleasedAt IS NULL
            ORDER BY s.ClaimedAt DESC;
            """, new { days, listSize, fromUtc }, cancellationToken);

        var k = await grid.ReadSingleAsync<Totals>();

        return Ok(new WarehouseDashboardSlice(
            k.ActiveMaterials, k.StockedMaterialCount, k.InventoryQuantity, k.InventoryValue, k.ActivePickingCount,
            k.LowStockCount, k.NetQtyDelta, k.NetValueDelta, k.UnresolvedSapDiffsCount, k.RejectedSapBatchesCount,
            k.LatestSapIssueAt,
            (await grid.ReadAsync<DashboardLowStockDto>()).ToList(),
            (await grid.ReadAsync<DashboardFlowRow>()).ToList(),
            (await grid.ReadAsync<DashboardPickingRow>()).ToList()));
    }

    private sealed class Totals
    {
        public int ActiveMaterials { get; init; }
        public int StockedMaterialCount { get; init; }
        public decimal InventoryQuantity { get; init; }
        public decimal InventoryValue { get; init; }
        public int ActivePickingCount { get; init; }
        public int LowStockCount { get; init; }
        public decimal NetQtyDelta { get; init; }
        public decimal NetValueDelta { get; init; }
        public int UnresolvedSapDiffsCount { get; init; }
        public int RejectedSapBatchesCount { get; init; }
        public DateTime? LatestSapIssueAt { get; init; }
    }
}
