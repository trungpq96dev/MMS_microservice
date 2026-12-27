/* Stored procedure, tach tu ban monolith. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ============================================================= AUDIT LOGS == */

CREATE OR ALTER PROCEDURE dbo.usp_AuditLogs_Insert
    @UserId        INT              = NULL,
    @UserName      NVARCHAR(64)     = NULL,
    @Action        NVARCHAR(64),
    @EntityType    NVARCHAR(64),
    @EntityId      NVARCHAR(64)     = NULL,
    @OldValue      NVARCHAR(MAX)    = NULL,
    @NewValue      NVARCHAR(MAX)    = NULL,
    @DeviceId      NVARCHAR(128)    = NULL,
    @IPAddress     NVARCHAR(64)     = NULL,
    @Description   NVARCHAR(500)    = NULL,
    @CorrelationId UNIQUEIDENTIFIER = NULL,
    @CreatedAt     DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.AuditLogs
        (UserId, UserName, Action, EntityType, EntityId, OldValue, NewValue,
         DeviceId, IPAddress, Description, CorrelationId, CreatedAt)
    VALUES
        (@UserId, @UserName, @Action, @EntityType, @EntityId, @OldValue, @NewValue,
         @DeviceId, @IPAddress, @Description, @CorrelationId, @CreatedAt);
END
GO

/* =============================================================================
   25_sp_budget_requests_email.sql
   Phase 2 Stored Procedures: DocumentCounters (dùng chung), Budgets,
   IssueRequests (multi-resultset Header+Details+Approvals), EmailNotifications.
   ============================================================================= */

/* ======================================================== DOCUMENT COUNTERS == */

CREATE OR ALTER PROCEDURE dbo.usp_DocumentCounters_Next
    @Prefix    NVARCHAR(16),
    @PeriodKey NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    MERGE dbo.DocumentCounters WITH (HOLDLOCK) AS target
    USING (SELECT @Prefix AS Prefix, @PeriodKey AS PeriodKey) AS source
        ON target.Prefix = source.Prefix AND target.PeriodKey = source.PeriodKey
    WHEN MATCHED THEN
        UPDATE SET NextValue = target.NextValue + 1, UpdatedAt = SYSUTCDATETIME()
    WHEN NOT MATCHED THEN
        INSERT (Prefix, PeriodKey, NextValue) VALUES (source.Prefix, source.PeriodKey, 2)
    OUTPUT CASE WHEN $action = 'INSERT' THEN 1 ELSE INSERTED.NextValue - 1 END;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_AddBalance
    @MaterialId  INT,
    @WarehouseId INT,
    @Quantity    DECIMAL(18,4),
    @UnitCost    DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;

    MERGE dbo.InventoryBalances WITH (HOLDLOCK) AS t
    USING (SELECT @MaterialId AS MaterialId, @WarehouseId AS WarehouseId) AS s
        ON t.MaterialId = s.MaterialId AND t.WarehouseId = s.WarehouseId
    WHEN MATCHED THEN
        UPDATE SET
            OnHandQuantity = t.OnHandQuantity + @Quantity,
            AverageCost    = CASE
                WHEN t.OnHandQuantity + @Quantity = 0 THEN t.AverageCost
                ELSE (t.OnHandQuantity * t.AverageCost + @Quantity * @UnitCost)
                     / (t.OnHandQuantity + @Quantity)
            END,
            LastMovementAt = SYSUTCDATETIME(),
            UpdatedAt      = SYSUTCDATETIME()
    WHEN NOT MATCHED THEN
        INSERT (MaterialId, WarehouseId, OnHandQuantity, AverageCost, LastMovementAt)
        VALUES (@MaterialId, @WarehouseId, @Quantity, @UnitCost, SYSUTCDATETIME())
    OUTPUT INSERTED.OnHandQuantity;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_AddInTransit
    @MaterialId  INT,
    @WarehouseId INT,
    @Delta       DECIMAL(18,4)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.InventoryBalances
    SET    InTransitQuantity = InTransitQuantity + @Delta,
           LastMovementAt    = SYSUTCDATETIME()
    WHERE  MaterialId = @MaterialId AND WarehouseId = @WarehouseId
      AND  InTransitQuantity + @Delta >= 0;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_ConsumeBalance
    @MaterialId  INT,
    @WarehouseId INT,
    @Quantity    DECIMAL(18,4)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.InventoryBalances
    SET    OnHandQuantity = OnHandQuantity - @Quantity,
           LastMovementAt = SYSUTCDATETIME(),
           UpdatedAt      = SYSUTCDATETIME()
    OUTPUT INSERTED.OnHandQuantity
    WHERE  MaterialId = @MaterialId
      AND  WarehouseId = @WarehouseId
      AND  OnHandQuantity - ReservedQuantity >= @Quantity;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_ConsumeLot
    @LotId    INT,
    @Quantity DECIMAL(18,4)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.InventoryLots
    SET    OnHandQuantity = OnHandQuantity - @Quantity,
           Status         = CASE WHEN OnHandQuantity - @Quantity = 0 THEN N'Depleted' ELSE Status END,
           UpdatedAt      = SYSUTCDATETIME()
    WHERE  Id = @LotId
      AND  OnHandQuantity - ReservedQuantity >= @Quantity;

    SELECT @@ROWCOUNT;
END
GO

/* ------------------------------------------- 4. Aging Report SP ------------ */
CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetAgingReport
    @WarehouseId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);

    SELECT l.Id AS LotId,
           l.LotNumber,
           m.Id AS MaterialId,
           m.MaterialCode,
           m.MaterialName,
           u.Code AS UomCode,
           w.Id AS WarehouseId,
           w.Code AS WarehouseCode,
           b.Code AS BinCode,
           l.ReceiptDate,
           DATEDIFF(DAY, l.ReceiptDate, @Today) AS AgeDays,
           CASE
               WHEN DATEDIFF(DAY, l.ReceiptDate, @Today) <= 30 THEN N'0-30 days'
               WHEN DATEDIFF(DAY, l.ReceiptDate, @Today) <= 60 THEN N'31-60 days'
               WHEN DATEDIFF(DAY, l.ReceiptDate, @Today) <= 90 THEN N'61-90 days'
               ELSE N'>90 days'
           END AS AgeBucket,
           l.OnHandQuantity,
           l.AvailableQuantity,
           CAST(l.OnHandQuantity * l.UnitCost AS DECIMAL(18,2)) AS StockValue
    FROM   dbo.InventoryLots l
    JOIN   dbo.MaterialReplicas m        ON m.Id = l.MaterialId
    JOIN   dbo.UnitReplicas u   ON u.Id = m.UomId
    JOIN   dbo.WarehouseReplicas w       ON w.Id = l.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = l.BinId
    WHERE  l.OnHandQuantity > 0
      AND  (@WarehouseId IS NULL OR l.WarehouseId = @WarehouseId)
    ORDER BY DATEDIFF(DAY, l.ReceiptDate, @Today) DESC, m.MaterialCode ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetBalance
    @MaterialId  INT,
    @WarehouseId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT b.Id, b.MaterialId, b.WarehouseId,
           b.OnHandQuantity, b.ReservedQuantity, b.InTransitQuantity, b.AvailableQuantity,
           b.LastMovementAt,
           m.MaterialCode, m.MaterialName, m.MinStockLevel,
           u.Code AS UomCode,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           (SELECT COUNT(1) FROM dbo.InventoryLots l
            WHERE l.MaterialId = b.MaterialId AND l.WarehouseId = b.WarehouseId
              AND l.OnHandQuantity > 0) AS LotCount
    FROM dbo.InventoryBalances b
    JOIN dbo.MaterialReplicas       m ON m.Id = b.MaterialId
    JOIN dbo.UnitReplicas  u ON u.Id = m.UomId
    JOIN dbo.WarehouseReplicas      w ON w.Id = b.WarehouseId
    WHERE b.MaterialId = @MaterialId AND b.WarehouseId = @WarehouseId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetDailyReconciliation
    @FromUtc         DATETIME2(3),
    @ToUtc           DATETIME2(3),
    @TzOffsetMinutes INT           = 0,
    @WarehouseId     INT           = NULL,
    @Material        NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @MatTrim      NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Material)), N'');
    DECLARE @MaterialLike NVARCHAR(204) = CASE WHEN @MatTrim IS NULL THEN NULL ELSE N'%' + @MatTrim + N'%' END;

    -- 1. Toàn bộ cặp (Vật tư x Kho) kèm tồn đầu kỳ trước @FromUtc và tồn thực tế hiện tại
    SELECT
        b.MaterialId,
        m.MaterialCode,
        m.MaterialName,
        u.Code                                             AS UomCode,
        ISNULL(m.MinStockLevel, CAST(0 AS DECIMAL(18, 4))) AS MinStock,
        b.WarehouseId,
        w.Code                                             AS WarehouseCode,
        w.Name                                             AS WarehouseName,
        b.OnHandQuantity                                   AS CurrentStock,
        ISNULL((
            SELECT SUM(l.QuantityIn - l.QuantityOut)
            FROM dbo.InventoryLedger l
            WHERE l.MaterialId  = b.MaterialId
              AND l.WarehouseId = b.WarehouseId
              AND l.CreatedAt   < @FromUtc
        ), CAST(0 AS DECIMAL(18, 4)))                      AS OpeningStock
    FROM dbo.InventoryBalances b
    JOIN dbo.MaterialReplicas         m ON m.Id = b.MaterialId
    JOIN dbo.UnitReplicas    u ON u.Id = m.UomId
    JOIN dbo.WarehouseReplicas        w ON w.Id = b.WarehouseId
    WHERE (@WarehouseId  IS NULL OR b.WarehouseId = @WarehouseId)
      AND (@MaterialLike IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
    ORDER BY m.MaterialCode ASC, w.Code ASC;

    -- 2. Toàn bộ biến động In / Out theo ngày địa phương (gồm cả Seed để đối soát khớp 100%)
    SELECT
        g.MaterialId,
        g.WarehouseId,
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE) AS LocalDate,
        SUM(g.QuantityIn)                                            AS DayIn,
        SUM(g.QuantityOut)                                           AS DayOut
    FROM dbo.InventoryLedger g
    JOIN dbo.MaterialReplicas       m ON m.Id = g.MaterialId
    WHERE g.CreatedAt >= @FromUtc
      AND g.CreatedAt <= @ToUtc
      AND (@WarehouseId  IS NULL OR g.WarehouseId = @WarehouseId)
      AND (@MaterialLike IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
    GROUP BY
        g.MaterialId,
        g.WarehouseId,
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE)
    ORDER BY
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE) ASC;
END;
GO

/* ------------------------------------------- 3. Expiry Alerts SP ----------- */
CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetExpiryAlerts
    @WarehouseId INT = NULL,
    @DaysAhead   INT = 30
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Today DATE = CAST(SYSUTCDATETIME() AS DATE);
    DECLARE @Limit DATE = DATEADD(DAY, ISNULL(@DaysAhead, 30), @Today);

    SELECT l.Id AS LotId,
           l.LotNumber,
           m.Id AS MaterialId,
           m.MaterialCode,
           m.MaterialName,
           u.Code AS UomCode,
           m.PickingStrategy,
           w.Id AS WarehouseId,
           w.Code AS WarehouseCode,
           b.Code AS BinCode,
           l.ReceiptDate,
           COALESCE(l.ExpiryDate, m.ExpiryDate) AS ExpiryDate,
           DATEDIFF(DAY, @Today, COALESCE(l.ExpiryDate, m.ExpiryDate)) AS DaysRemaining,
           l.OnHandQuantity,
           l.AvailableQuantity,
           CASE
               WHEN COALESCE(l.ExpiryDate, m.ExpiryDate) < @Today THEN N'Expired'
               WHEN COALESCE(l.ExpiryDate, m.ExpiryDate) <= @Limit THEN N'ExpiringSoon'
               ELSE N'OK'
           END AS AlertLevel
    FROM   dbo.InventoryLots l
    JOIN   dbo.MaterialReplicas m        ON m.Id = l.MaterialId
    JOIN   dbo.UnitReplicas u   ON u.Id = m.UomId
    JOIN   dbo.WarehouseReplicas w       ON w.Id = l.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = l.BinId
    WHERE  l.OnHandQuantity > 0
      AND  (@WarehouseId IS NULL OR l.WarehouseId = @WarehouseId)
      AND  COALESCE(l.ExpiryDate, m.ExpiryDate) IS NOT NULL
      AND  COALESCE(l.ExpiryDate, m.ExpiryDate) <= @Limit
    ORDER BY COALESCE(l.ExpiryDate, m.ExpiryDate) ASC, l.ReceiptDate ASC;
END
GO

/* =============================================================================
   73_sp_inventory_daily_matrices_and_remove_transfers.sql
   1. dbo.usp_Inventory_GetInboundDailyMatrix: ma trận nhập kho theo ngày
      (In & Stock còn lại cuối ngày), không có cột tiền.
   2. dbo.usp_Inventory_GetDailyReconciliation: ma trận đối soát tồn kho
      Opening -> (In / Out) từng ngày -> Total In / Total Out / Closing.
      Bao gồm toàn bộ biến động trong dbo.InventoryLedger (kể cả Seed) để đảm
      bảo hằng đẳng thức Opening + Total In - Total Out = Closing = CurrentStock.
   3. Gỡ bỏ quyền Stock Transfers khỏi RolePermissions & Permissions (không thuộc GPS).
   Idempotent: CREATE OR ALTER PROCEDURE + conditional DELETE.
   ============================================================================= */

CREATE   PROCEDURE dbo.usp_Inventory_GetInboundDailyMatrix
    @FromUtc         DATETIME2(3),
    @ToUtc           DATETIME2(3),
    @TzOffsetMinutes INT           = 0,
    @WarehouseId     INT           = NULL,
    @TransactionType NVARCHAR(24)  = NULL,
    @Material        NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TypeFilter   NVARCHAR(24)  = NULLIF(LTRIM(RTRIM(@TransactionType)), N'');
    DECLARE @MatTrim      NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Material)), N'');
    DECLARE @MaterialLike NVARCHAR(204) = CASE WHEN @MatTrim IS NULL THEN NULL ELSE N'%' + @MatTrim + N'%' END;

    -- 1. Toàn bộ cặp (Vật tư x Kho) kèm tồn đầu kỳ trước @FromUtc
    SELECT
        b.MaterialId,
        m.MaterialCode,
        m.MaterialName,
        u.Code                                             AS UomCode,
        ISNULL(m.MinStockLevel, CAST(0 AS DECIMAL(18, 4))) AS MinStock,
        b.WarehouseId,
        w.Code                                             AS WarehouseCode,
        w.Name                                             AS WarehouseName,
        b.OnHandQuantity                                   AS CurrentStock,
        ISNULL((
            SELECT SUM(l.QuantityIn - l.QuantityOut)
            FROM dbo.InventoryLedger l
            WHERE l.MaterialId  = b.MaterialId
              AND l.WarehouseId = b.WarehouseId
              AND l.CreatedAt   < @FromUtc
        ), CAST(0 AS DECIMAL(18, 4)))                      AS OpeningStock
    FROM dbo.InventoryBalances b
    JOIN dbo.MaterialReplicas         m ON m.Id = b.MaterialId
    JOIN dbo.UnitReplicas    u ON u.Id = m.UomId
    JOIN dbo.WarehouseReplicas        w ON w.Id = b.WarehouseId
    WHERE (@WarehouseId  IS NULL OR b.WarehouseId = @WarehouseId)
      AND (@MaterialLike IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
    ORDER BY m.MaterialCode ASC, w.Code ASC;

    -- 2. Biến động gộp theo (Vật tư x Kho x Ngày địa phương) trong kỳ
    SELECT
        g.MaterialId,
        g.WarehouseId,
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE) AS LocalDate,
        SUM(g.QuantityIn)                                            AS DayAllIn,
        SUM(g.QuantityOut)                                           AS DayAllOut,
        SUM(CASE
            WHEN g.ReferenceType <> N'Seed'
             AND (
                    (@TypeFilter IS NULL AND g.TransactionType IN (N'GoodsReceipt', N'TransferIn'))
                 OR (@TypeFilter IS NOT NULL AND g.TransactionType = @TypeFilter)
                 )
            THEN g.QuantityIn
            ELSE CAST(0 AS DECIMAL(18, 4))
        END)                                                         AS DayIn,
        MAX(CASE WHEN g.ReferenceType <> N'Seed' THEN 1 ELSE 0 END)  AS HasNonSeedActivity
    FROM dbo.InventoryLedger g
    JOIN dbo.MaterialReplicas       m ON m.Id = g.MaterialId
    WHERE g.CreatedAt >= @FromUtc
      AND g.CreatedAt <= @ToUtc
      AND (@WarehouseId  IS NULL OR g.WarehouseId = @WarehouseId)
      AND (@MaterialLike IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
    GROUP BY
        g.MaterialId,
        g.WarehouseId,
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE)
    ORDER BY
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE) ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetLotById
    @LotId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT l.Id, l.LotNumber, l.MaterialId, l.WarehouseId, l.BinId,
           l.ReceiptDate, l.UnitCost, l.ReceivedQuantity, l.OnHandQuantity,
           l.ReservedQuantity, l.AvailableQuantity, l.Status, l.CreatedAt, l.UpdatedAt,
           m.MaterialCode, m.MaterialName,
           w.Code AS WarehouseCode, bin.Code AS BinCode
    FROM dbo.InventoryLots l
    JOIN dbo.MaterialReplicas   m ON m.Id = l.MaterialId
    JOIN dbo.WarehouseReplicas  w ON w.Id = l.WarehouseId
    LEFT JOIN dbo.BinReplicas bin ON bin.Id = l.BinId
    WHERE l.Id = @LotId;
END
GO

/* --------------------------------- 7. Picking Lots + FEFO fields ----------- */
CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetLotStockForUpdate
    @MaterialId  INT,
    @WarehouseId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT l.Id AS LotId,
           l.LotNumber,
           l.ReceiptDate,
           l.OnHandQuantity - l.ReservedQuantity AS AvailableQuantity,
           l.UnitCost,
           COALESCE(l.ExpiryDate, m.ExpiryDate) AS ExpiryDate,
           ISNULL(m.PickingStrategy, N'FIFO') AS PickingStrategy
    FROM   dbo.InventoryLots l WITH (UPDLOCK, ROWLOCK)
    JOIN   dbo.MaterialReplicas m ON m.Id = l.MaterialId
    WHERE  l.MaterialId = @MaterialId
      AND  l.WarehouseId = @WarehouseId
      AND  l.Status = N'Active'
      AND  l.OnHandQuantity - l.ReservedQuantity > 0
    ORDER BY
        CASE WHEN ISNULL(m.PickingStrategy, N'FIFO') = N'FEFO' THEN
            CASE WHEN COALESCE(l.ExpiryDate, m.ExpiryDate) IS NULL THEN 1 ELSE 0 END
        ELSE 0 END,
        CASE WHEN ISNULL(m.PickingStrategy, N'FIFO') = N'FEFO' THEN COALESCE(l.ExpiryDate, m.ExpiryDate) END ASC,
        l.ReceiptDate ASC,
        l.Id ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetLots
    @MaterialId    INT,
    @WarehouseId   INT,
    @OnlyAvailable BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    SELECT l.Id, l.LotNumber, l.MaterialId, l.WarehouseId, l.BinId,
           l.ReceiptDate, l.UnitCost, l.ReceivedQuantity, l.OnHandQuantity,
           l.ReservedQuantity, l.AvailableQuantity, l.Status, l.CreatedAt, l.UpdatedAt,
           m.MaterialCode, m.MaterialName,
           w.Code AS WarehouseCode, bin.Code AS BinCode
    FROM dbo.InventoryLots l
    JOIN dbo.MaterialReplicas   m ON m.Id = l.MaterialId
    JOIN dbo.WarehouseReplicas  w ON w.Id = l.WarehouseId
    LEFT JOIN dbo.BinReplicas bin ON bin.Id = l.BinId
    WHERE l.MaterialId = @MaterialId AND l.WarehouseId = @WarehouseId
      AND (@OnlyAvailable = 0 OR l.OnHandQuantity - l.ReservedQuantity > 0)
    ORDER BY l.ReceiptDate, l.Id;
END
GO

/* =============================================================================
   65_sp_outbound_daily_matrix.sql
   Ma trận Outbound Stock theo ngày trong kỳ:
   - Result set 1: Toàn bộ cặp (Vật tư x Kho) có số dư hoặc có phát sinh, kèm
     tồn đầu kỳ (OpeningStock trước @FromUtc) và MinStock.
   - Result set 2: Tổng hợp biến động theo từng ngày địa phương trong kỳ
     [@FromUtc .. @ToUtc] gồm:
       * DayIn: tổng nhập trong ngày (để tính tồn cuối ngày chính xác)
       * DayAllOut: tổng xuất thực trong ngày (để tính tồn cuối ngày chính xác)
       * DayOut: tổng xuất khớp loại đang lọc (GoodsIssue / TransferOut / cả hai)
       * HasNonSeedActivity: 1 nếu ngày đó có giao dịch nghiệp vụ thật (không phải Seed)

   Không trả bất kỳ trường tiền tệ nào.
   Idempotent: CREATE OR ALTER PROCEDURE.
   ============================================================================= */

CREATE   PROCEDURE dbo.usp_Inventory_GetOutboundDailyMatrix
    @FromUtc         DATETIME2(3),
    @ToUtc           DATETIME2(3),
    @TzOffsetMinutes INT           = 0,
    @WarehouseId     INT           = NULL,
    @TransactionType NVARCHAR(24)  = NULL,
    @Material        NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TypeFilter   NVARCHAR(24)  = NULLIF(LTRIM(RTRIM(@TransactionType)), N'');
    DECLARE @MatTrim      NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Material)), N'');
    DECLARE @MaterialLike NVARCHAR(204) = CASE WHEN @MatTrim IS NULL THEN NULL ELSE N'%' + @MatTrim + N'%' END;

    -- 1. Toàn bộ cặp (Vật tư x Kho) đang quản lý tồn kho, kèm tồn đầu kỳ trước @FromUtc
    SELECT
        b.MaterialId,
        m.MaterialCode,
        m.MaterialName,
        u.Code                       AS UomCode,
        ISNULL(m.MinStockLevel, CAST(0 AS DECIMAL(18, 4))) AS MinStock,
        b.WarehouseId,
        w.Code                       AS WarehouseCode,
        w.Name                       AS WarehouseName,
        b.OnHandQuantity             AS CurrentStock,
        ISNULL((
            SELECT SUM(l.QuantityIn - l.QuantityOut)
            FROM dbo.InventoryLedger l
            WHERE l.MaterialId  = b.MaterialId
              AND l.WarehouseId = b.WarehouseId
              AND l.CreatedAt   < @FromUtc
        ), CAST(0 AS DECIMAL(18, 4))) AS OpeningStock
    FROM dbo.InventoryBalances b
    JOIN dbo.MaterialReplicas         m ON m.Id = b.MaterialId
    JOIN dbo.UnitReplicas    u ON u.Id = m.UomId
    JOIN dbo.WarehouseReplicas        w ON w.Id = b.WarehouseId
    WHERE (@WarehouseId  IS NULL OR b.WarehouseId = @WarehouseId)
      AND (@MaterialLike IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
    ORDER BY m.MaterialCode ASC, w.Code ASC;

    -- 2. Biến động gộp theo (Vật tư x Kho x Ngày địa phương) trong kỳ
    SELECT
        g.MaterialId,
        g.WarehouseId,
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE) AS LocalDate,
        SUM(g.QuantityIn)                                            AS DayIn,
        SUM(g.QuantityOut)                                           AS DayAllOut,
        SUM(CASE
            WHEN g.ReferenceType <> N'Seed'
             AND (
                    (@TypeFilter IS NULL AND g.TransactionType IN (N'GoodsIssue', N'TransferOut'))
                 OR (@TypeFilter IS NOT NULL AND g.TransactionType = @TypeFilter)
                 )
            THEN g.QuantityOut
            ELSE CAST(0 AS DECIMAL(18, 4))
        END)                                                         AS DayOut,
        MAX(CASE WHEN g.ReferenceType <> N'Seed' THEN 1 ELSE 0 END)  AS HasNonSeedActivity
    FROM dbo.InventoryLedger g
    JOIN dbo.MaterialReplicas       m ON m.Id = g.MaterialId
    WHERE g.CreatedAt >= @FromUtc
      AND g.CreatedAt <= @ToUtc
      AND (@WarehouseId  IS NULL OR g.WarehouseId = @WarehouseId)
      AND (@MaterialLike IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
    GROUP BY
        g.MaterialId,
        g.WarehouseId,
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE)
    ORDER BY
        CAST(DATEADD(MINUTE, @TzOffsetMinutes, g.CreatedAt) AS DATE) ASC;
END
GO

/* ========================================================== OUTBOUND STOCK == */

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetOutboundStock
    @WarehouseId     INT           = NULL,
    @TransactionType NVARCHAR(24)  = NULL,
    @FromUtc         DATETIME2(3)  = NULL,
    @ToUtc           DATETIME2(3)  = NULL,
    @Material        NVARCHAR(200) = NULL,   -- cột Material (mã hoặc tên)
    @Document        NVARCHAR(200) = NULL,   -- cột Document # của nhật ký
    @IssueNote       NVARCHAR(200) = NULL,   -- cột Issue Note #
    @IssueRequest    NVARCHAR(200) = NULL,   -- cột Issue Request
    @Department      NVARCHAR(200) = NULL,   -- cột Department (mã hoặc tên)
    @Offset          INT           = 0,
    @PageSize        INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TypeFilter NVARCHAR(24) = NULLIF(LTRIM(RTRIM(@TransactionType)), N'');

    DECLARE @MaterialLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Material)),     N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Material))     + N'%' END;
    DECLARE @DocumentLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Document)),     N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Document))     + N'%' END;
    DECLARE @NoteLike     NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@IssueNote)),    N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@IssueNote))    + N'%' END;
    DECLARE @RequestLike  NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@IssueRequest)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@IssueRequest)) + N'%' END;
    DECLARE @DeptLike     NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Department)),   N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Department))   + N'%' END;

    -- 1. KPI tổng hợp xuất kho
    SELECT
        COUNT(DISTINCT COALESCE(g.ReferenceNo, CONCAT(g.ReferenceType, N'#', g.ReferenceId))) AS DocumentCount,
        ISNULL(SUM(g.QuantityOut), 0)                                                         AS TotalQuantity,
        ISNULL(SUM(g.QuantityOut * ISNULL(g.UnitCost, 0)), 0)                                 AS TotalAmount,
        (SELECT COUNT(1)
         FROM dbo.Packages p
         WHERE p.Status = N'Issued'
           AND (@WarehouseId IS NULL OR p.WarehouseId = @WarehouseId))                        AS SecondaryPackageCount
    FROM dbo.InventoryLedger g
    JOIN dbo.MaterialReplicas m ON m.Id = g.MaterialId
    WHERE g.TransactionType IN (N'GoodsIssue', N'TransferOut')
      AND g.ReferenceType <> N'Seed'
      AND (@WarehouseId   IS NULL OR g.WarehouseId = @WarehouseId)
      AND (@TypeFilter    IS NULL OR g.TransactionType = @TypeFilter)
      AND (@FromUtc       IS NULL OR g.CreatedAt >= @FromUtc)
      AND (@ToUtc         IS NULL OR g.CreatedAt <= @ToUtc)
      AND (@MaterialLike  IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
      AND (@DocumentLike  IS NULL OR g.ReferenceNo  LIKE @DocumentLike);

    -- 2. Tổng hợp xuất kho theo Vật tư x Kho
    SELECT TOP (200)
        g.MaterialId,
        m.MaterialCode,
        m.MaterialName,
        u.Code                                                                                AS UomCode,
        g.WarehouseId,
        w.Code                                                                                AS WarehouseCode,
        w.Name                                                                                AS WarehouseName,
        SUM(CASE WHEN g.TransactionType = N'GoodsIssue'  THEN g.QuantityOut ELSE 0 END)       AS PrimaryQuantity,
        SUM(CASE WHEN g.TransactionType = N'TransferOut' THEN g.QuantityOut ELSE 0 END)       AS TransferQuantity,
        SUM(g.QuantityOut)                                                                    AS TotalQuantity,
        SUM(g.QuantityOut * ISNULL(g.UnitCost, 0))                                            AS TotalAmount,
        COUNT(1)                                                                              AS MovementCount,
        ISNULL(b.OnHandQuantity, 0)                                                           AS CurrentOnHand,
        MAX(g.CreatedAt)                                                                      AS LastMovementAt
    FROM dbo.InventoryLedger g
    JOIN dbo.MaterialReplicas      m ON m.Id = g.MaterialId
    JOIN dbo.UnitReplicas u ON u.Id = m.UomId
    JOIN dbo.WarehouseReplicas     w ON w.Id = g.WarehouseId
    LEFT JOIN dbo.InventoryBalances b
           ON b.MaterialId = g.MaterialId AND b.WarehouseId = g.WarehouseId
    WHERE g.TransactionType IN (N'GoodsIssue', N'TransferOut')
      AND g.ReferenceType <> N'Seed'
      AND (@WarehouseId   IS NULL OR g.WarehouseId = @WarehouseId)
      AND (@TypeFilter    IS NULL OR g.TransactionType = @TypeFilter)
      AND (@FromUtc       IS NULL OR g.CreatedAt >= @FromUtc)
      AND (@ToUtc         IS NULL OR g.CreatedAt <= @ToUtc)
      AND (@MaterialLike  IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
      AND (@DocumentLike  IS NULL OR g.ReferenceNo  LIKE @DocumentLike)
    GROUP BY g.MaterialId, m.MaterialCode, m.MaterialName, u.Code,
             g.WarehouseId, w.Code, w.Name, b.OnHandQuantity
    ORDER BY MAX(g.CreatedAt) DESC, m.MaterialCode ASC;

    -- 3. Tổng số dòng nhật ký xuất kho
    SELECT COUNT(1)
    FROM dbo.InventoryLedger g
    JOIN dbo.MaterialReplicas m ON m.Id = g.MaterialId
    WHERE g.TransactionType IN (N'GoodsIssue', N'TransferOut')
      AND g.ReferenceType <> N'Seed'
      AND (@WarehouseId   IS NULL OR g.WarehouseId = @WarehouseId)
      AND (@TypeFilter    IS NULL OR g.TransactionType = @TypeFilter)
      AND (@FromUtc       IS NULL OR g.CreatedAt >= @FromUtc)
      AND (@ToUtc         IS NULL OR g.CreatedAt <= @ToUtc)
      AND (@MaterialLike  IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
      AND (@DocumentLike  IS NULL OR g.ReferenceNo  LIKE @DocumentLike);

    -- 4. Nhật ký xuất kho (phân trang)
    SELECT g.Id, g.TransactionType, g.MaterialId, g.WarehouseId, g.BinId, g.LotId,
           g.QuantityIn, g.QuantityOut, g.BalanceAfter, g.UnitCost,
           g.ReferenceType, g.ReferenceId, g.ReferenceNo,
           g.UserId, g.UserName, g.Note, g.CreatedAt,
           m.MaterialCode, m.MaterialName, w.Code AS WarehouseCode, l.LotNumber
    FROM dbo.InventoryLedger g
    JOIN dbo.MaterialReplicas  m ON m.Id = g.MaterialId
    JOIN dbo.WarehouseReplicas w ON w.Id = g.WarehouseId
    LEFT JOIN dbo.InventoryLots l ON l.Id = g.LotId
    WHERE g.TransactionType IN (N'GoodsIssue', N'TransferOut')
      AND g.ReferenceType <> N'Seed'
      AND (@WarehouseId   IS NULL OR g.WarehouseId = @WarehouseId)
      AND (@TypeFilter    IS NULL OR g.TransactionType = @TypeFilter)
      AND (@FromUtc       IS NULL OR g.CreatedAt >= @FromUtc)
      AND (@ToUtc         IS NULL OR g.CreatedAt <= @ToUtc)
      AND (@MaterialLike  IS NULL OR m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
      AND (@DocumentLike  IS NULL OR g.ReferenceNo  LIKE @DocumentLike)
    ORDER BY g.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

    -- 5. Phiếu xuất kho (IssueTransactions) gần nhất
    SELECT TOP (50)
        it.Id,
        it.TransactionNumber,
        it.IssueRequestId,
        ir.RequestNumber,
        d.Code      AS DepartmentCode,
        d.Name      AS DepartmentName,
        w.Code      AS WarehouseCode,
        u.FullName  AS IssuedByName,
        it.TransactionDate,
        it.TotalQuantity,
        it.TotalAmount,
        it.IsShortClosed,
        it.ClosingReason,
        (SELECT COUNT(1) FROM dbo.IssueTransactionLines l WHERE l.IssueTransactionId = it.Id) AS LineCount
    FROM dbo.IssueTransactions it
    JOIN dbo.PickOrders ir ON ir.Id = it.IssueRequestId
    JOIN dbo.DepartmentReplicas   d  ON d.Id  = ir.DepartmentId
    JOIN dbo.WarehouseReplicas    w  ON w.Id  = it.WarehouseId
    JOIN dbo.UserReplicas         u  ON u.Id  = it.IssuedByUserId
    WHERE (@WarehouseId   IS NULL OR it.WarehouseId = @WarehouseId)
      AND (@FromUtc       IS NULL OR it.TransactionDate >= @FromUtc)
      AND (@ToUtc         IS NULL OR it.TransactionDate <= @ToUtc)
      AND (@NoteLike      IS NULL OR it.TransactionNumber LIKE @NoteLike)
      AND (@RequestLike   IS NULL OR ir.RequestNumber     LIKE @RequestLike)
      AND (@DeptLike      IS NULL OR d.Code LIKE @DeptLike OR d.Name LIKE @DeptLike)
    ORDER BY it.TransactionDate DESC, it.Id DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_GetStockByBin
    @WarehouseId INT = NULL,
    @MaterialId  INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT    w.Id                AS WarehouseId,
              w.Code              AS WarehouseCode,
              b.Id                AS BinId,
              b.Code              AS BinCode,
              b.Name              AS BinName,
              m.Id                AS MaterialId,
              m.MaterialCode,
              m.MaterialName,
              u.Code              AS UomCode,
              SUM(l.OnHandQuantity)                          AS OnHandQuantity,
              SUM(l.OnHandQuantity - l.ReservedQuantity)     AS AvailableQuantity,
              COUNT(*)                                       AS LotCount,
              ISNULL(SUM(pkg.Cnt), 0)                        AS PackageCount,
              MIN(l.ReceiptDate)                             AS OldestReceiptDate
    FROM      dbo.InventoryLots  l
    JOIN      dbo.MaterialReplicas      m  ON m.Id = l.MaterialId
    JOIN      dbo.UnitReplicas u  ON u.Id = m.UomId
    JOIN      dbo.WarehouseReplicas     w  ON w.Id = l.WarehouseId
    LEFT JOIN dbo.BinReplicas  b  ON b.Id = l.BinId
    OUTER APPLY (
        SELECT COUNT(*) AS Cnt
        FROM   dbo.Packages p
        WHERE  p.LotId  = l.Id
          AND  p.Status = N'Available'
    ) pkg
    WHERE     l.OnHandQuantity > 0
      AND     (@WarehouseId IS NULL OR l.WarehouseId = @WarehouseId)
      AND     (@MaterialId  IS NULL OR l.MaterialId  = @MaterialId)
    GROUP BY  w.Id, w.Code, b.Id, b.Code, b.Name,
              m.Id, m.MaterialCode, m.MaterialName, u.Code
    ORDER BY  w.Code, b.Code, m.MaterialCode;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_InsertLedger
    @TransactionType NVARCHAR(24),
    @MaterialId      INT,
    @WarehouseId     INT,
    @BinId           INT           = NULL,
    @LotId           INT           = NULL,
    @QuantityIn      DECIMAL(18,4),
    @QuantityOut     DECIMAL(18,4),
    @BalanceAfter    DECIMAL(18,4),
    @UnitCost        DECIMAL(18,2) = NULL,
    @ReferenceType   NVARCHAR(32),
    @ReferenceId     INT           = NULL,
    @ReferenceNo     NVARCHAR(32)  = NULL,
    @UserId          INT           = NULL,
    @UserName        NVARCHAR(64)  = NULL,
    @Note            NVARCHAR(500) = NULL,
    @CreatedAt       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.InventoryLedger
        (TransactionType, MaterialId, WarehouseId, BinId, LotId,
         QuantityIn, QuantityOut, BalanceAfter, UnitCost,
         ReferenceType, ReferenceId, ReferenceNo, UserId, UserName, Note, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@TransactionType, @MaterialId, @WarehouseId, @BinId, @LotId,
         @QuantityIn, @QuantityOut, @BalanceAfter, @UnitCost,
         @ReferenceType, @ReferenceId, @ReferenceNo, @UserId, @UserName, @Note, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_InsertLot
    @LotNumber        NVARCHAR(32),
    @MaterialId       INT,
    @WarehouseId      INT,
    @BinId            INT           = NULL,
    @ReceiptDate      DATE,
    @UnitCost         DECIMAL(18,2),
    @ReceivedQuantity DECIMAL(18,4),
    @OnHandQuantity   DECIMAL(18,4),
    @Status           NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.InventoryLots
        (LotNumber, MaterialId, WarehouseId, BinId, ReceiptDate, UnitCost,
         ReceivedQuantity, OnHandQuantity, ReservedQuantity, Status)
    OUTPUT INSERTED.Id
    VALUES
        (@LotNumber, @MaterialId, @WarehouseId, @BinId, @ReceiptDate, @UnitCost,
         @ReceivedQuantity, @OnHandQuantity, 0, @Status);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_Reconcile
    @WarehouseId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT b.MaterialId, m.MaterialCode, b.WarehouseId, w.Code AS WarehouseCode,
           b.OnHandQuantity AS BalanceOnHand,
           ISNULL(led.Net, 0) AS LedgerOnHand,
           ISNULL(lot.OnHand, 0) AS LotOnHand,
           ISNULL(pkg.OnHand, 0) AS PackageOnHand,
           ISNULL(pkg.ExcessLots, 0) AS ExcessPackageLots
    FROM dbo.InventoryBalances b
    JOIN dbo.MaterialReplicas  m ON m.Id = b.MaterialId
    JOIN dbo.WarehouseReplicas w ON w.Id = b.WarehouseId
    OUTER APPLY (
        SELECT SUM(g.QuantityIn) - SUM(g.QuantityOut) AS Net
        FROM   dbo.InventoryLedger g
        WHERE  g.MaterialId = b.MaterialId AND g.WarehouseId = b.WarehouseId
    ) led
    OUTER APPLY (
        SELECT SUM(l.OnHandQuantity) AS OnHand
        FROM   dbo.InventoryLots l
        WHERE  l.MaterialId = b.MaterialId AND l.WarehouseId = b.WarehouseId
    ) lot
    OUTER APPLY (
        SELECT SUM(x.PackageQuantity) AS OnHand,
               SUM(CASE WHEN x.PackageQuantity > x.LotOnHand THEN 1 ELSE 0 END) AS ExcessLots
        FROM (
            SELECT l.Id,
                   l.OnHandQuantity AS LotOnHand,
                   ISNULL((SELECT SUM(p.Quantity)
                           FROM   dbo.Packages p
                           WHERE  p.LotId = l.Id AND p.Status = N'Available'), 0) AS PackageQuantity
            FROM   dbo.InventoryLots l
            WHERE  l.MaterialId = b.MaterialId AND l.WarehouseId = b.WarehouseId
        ) x
    ) pkg
    WHERE (@WarehouseId IS NULL OR b.WarehouseId = @WarehouseId)
    ORDER BY w.Code, m.MaterialCode;
END
GO

/* =============================================================================
   26_sp_inventory_picking.sql
   Phase 3 Stored Procedures: InventoryBalances, InventoryLots, InventoryLedger,
   Packages, PickingSessions, PickingScans, IssueTransactions.
   ============================================================================= */

/* =============================================================== INVENTORY == */

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_SearchBalances
    @MaterialId   INT           = NULL,
    @WarehouseId  INT           = NULL,
    @BelowMinOnly BIT           = 0,
    @Search       NVARCHAR(200) = NULL,
    @SortBy       NVARCHAR(64)  = NULL,
    @SortDesc     BIT           = 0,
    @Offset       INT           = 0,
    @PageSize     INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Trimmed NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Like    NVARCHAR(204) = CASE WHEN @Trimmed IS NULL THEN NULL ELSE N'%' + @Trimmed + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'materialcode', N'materialname', N'warehousecode', N'onhand', N'available')
        SET @SortKey = N'materialcode';

    SELECT COUNT(1)
    FROM dbo.InventoryBalances b
    JOIN dbo.MaterialReplicas m ON m.Id = b.MaterialId
    WHERE (@MaterialId   IS NULL OR b.MaterialId  = @MaterialId)
      AND (@WarehouseId  IS NULL OR b.WarehouseId = @WarehouseId)
      AND (@BelowMinOnly = 0     OR (m.MinStockLevel IS NOT NULL AND b.AvailableQuantity < m.MinStockLevel))
      AND (@Trimmed      IS NULL OR m.MaterialCode LIKE @Like OR m.MaterialName LIKE @Like);

    SELECT b.Id, b.MaterialId, b.WarehouseId,
           b.OnHandQuantity, b.ReservedQuantity, b.InTransitQuantity, b.AvailableQuantity,
           b.LastMovementAt,
           m.MaterialCode, m.MaterialName, m.MinStockLevel,
           u.Code AS UomCode,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           (SELECT COUNT(1) FROM dbo.InventoryLots l
            WHERE l.MaterialId = b.MaterialId AND l.WarehouseId = b.WarehouseId
              AND l.OnHandQuantity > 0) AS LotCount
    FROM dbo.InventoryBalances b
    JOIN dbo.MaterialReplicas       m ON m.Id = b.MaterialId
    JOIN dbo.UnitReplicas  u ON u.Id = m.UomId
    JOIN dbo.WarehouseReplicas      w ON w.Id = b.WarehouseId
    WHERE (@MaterialId   IS NULL OR b.MaterialId  = @MaterialId)
      AND (@WarehouseId  IS NULL OR b.WarehouseId = @WarehouseId)
      AND (@BelowMinOnly = 0     OR (m.MinStockLevel IS NOT NULL AND b.AvailableQuantity < m.MinStockLevel))
      AND (@Trimmed      IS NULL OR m.MaterialCode LIKE @Like OR m.MaterialName LIKE @Like)
    ORDER BY
        CASE WHEN @SortKey = N'materialcode'  AND @SortDesc = 0 THEN m.MaterialCode      END ASC,
        CASE WHEN @SortKey = N'materialcode'  AND @SortDesc = 1 THEN m.MaterialCode      END DESC,
        CASE WHEN @SortKey = N'materialname'  AND @SortDesc = 0 THEN m.MaterialName      END ASC,
        CASE WHEN @SortKey = N'materialname'  AND @SortDesc = 1 THEN m.MaterialName      END DESC,
        CASE WHEN @SortKey = N'warehousecode' AND @SortDesc = 0 THEN w.Code              END ASC,
        CASE WHEN @SortKey = N'warehousecode' AND @SortDesc = 1 THEN w.Code              END DESC,
        CASE WHEN @SortKey = N'onhand'        AND @SortDesc = 0 THEN b.OnHandQuantity    END ASC,
        CASE WHEN @SortKey = N'onhand'        AND @SortDesc = 1 THEN b.OnHandQuantity    END DESC,
        CASE WHEN @SortKey = N'available'     AND @SortDesc = 0 THEN b.AvailableQuantity END ASC,
        CASE WHEN @SortKey = N'available'     AND @SortDesc = 1 THEN b.AvailableQuantity END DESC,
        m.MaterialCode ASC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Inventory_SearchLedger
    @MaterialId      INT          = NULL,
    @WarehouseId     INT          = NULL,
    @TransactionType NVARCHAR(24) = NULL,
    @Offset          INT          = 0,
    @PageSize        INT          = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TypeFilter NVARCHAR(24) = NULLIF(LTRIM(RTRIM(@TransactionType)), N'');

    SELECT COUNT(1)
    FROM dbo.InventoryLedger g
    WHERE (@MaterialId  IS NULL OR g.MaterialId      = @MaterialId)
      AND (@WarehouseId IS NULL OR g.WarehouseId     = @WarehouseId)
      AND (@TypeFilter  IS NULL OR g.TransactionType = @TypeFilter);

    SELECT g.Id, g.TransactionType, g.MaterialId, g.WarehouseId, g.BinId, g.LotId,
           g.QuantityIn, g.QuantityOut, g.BalanceAfter, g.UnitCost,
           g.ReferenceType, g.ReferenceId, g.ReferenceNo,
           g.UserId, g.UserName, g.Note, g.CreatedAt,
           m.MaterialCode, m.MaterialName, w.Code AS WarehouseCode, l.LotNumber
    FROM dbo.InventoryLedger g
    JOIN dbo.MaterialReplicas  m ON m.Id = g.MaterialId
    JOIN dbo.WarehouseReplicas w ON w.Id = g.WarehouseId
    LEFT JOIN dbo.InventoryLots l ON l.Id = g.LotId
    WHERE (@MaterialId  IS NULL OR g.MaterialId      = @MaterialId)
      AND (@WarehouseId IS NULL OR g.WarehouseId     = @WarehouseId)
      AND (@TypeFilter  IS NULL OR g.TransactionType = @TypeFilter)
    ORDER BY g.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

/* --------------------------------------------- 2. SP GHI LÝ DO TỪNG DÒNG -- */

/* @ShortageReasonId NULL = bỏ chọn lý do (dòng quay lại trạng thái chưa xử lý). */
CREATE OR ALTER PROCEDURE dbo.usp_IssueRequestDetails_SetShortageReason
    @Id               INT,
    @ShortageReasonId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.PickOrderLines
    SET    ShortageReasonId = @ShortageReasonId,
           UpdatedAt        = SYSUTCDATETIME()
    WHERE  Id = @Id;

    SELECT @@ROWCOUNT;
END
GO

/* ------------------------------------------------------------ B8b --
   Chốt chặn cuối: đổi trạng thái kiện kèm điều kiện số lượng.

   Lọc ở B8a đóng con đường đã biết, nhưng điều kiện "kiện vẫn đúng số lượng
   lúc quét" là thứ bảo vệ được cả những con đường chưa biết. @ExpectedQuantity
   để mặc định NULL nên mọi chỗ gọi cũ giữ nguyên hành vi; chỗ nào có số lượng
   trong tay thì truyền vào. */
CREATE OR ALTER PROCEDURE dbo.usp_Packages_ChangeStatus
    @PackageId        INT,
    @FromStatus       NVARCHAR(16),
    @ToStatus         NVARCHAR(16),
    @IssuedAt         DATETIME2(3)   = NULL,
    @ExpectedQuantity DECIMAL(18,4)  = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Packages
    SET    Status    = @ToStatus,
           IssuedAt  = COALESCE(@IssuedAt, IssuedAt),
           UpdatedAt = SYSUTCDATETIME()
    WHERE  Id = @PackageId
      AND  Status = @FromStatus
      AND  (@ExpectedQuantity IS NULL OR Quantity = @ExpectedQuantity);

    SELECT @@ROWCOUNT;
END
GO

/* ------------------------------------------------------------ B8a --
   Xuất chuyển kho đọc kiện khả dụng của một lô rồi tách kiện nếu chuyến đi cần
   ít hơn một kiện. Kiện đang bị một phiếu lấy hàng giữ mà lọt vào đây thì nó
   bị bớt số lượng sau lưng phiếu ấy: lần quét ghi 10, kiện còn 5, và lúc phiếu
   hoàn tất kiện vẫn Available nên vẫn xuất trót lọt — sổ xuất 10 cho một kiện
   chỉ còn 5.

   Chỉ một chỗ gọi procedure này (TransferService.SendPackagesAsync), nên lọc
   ngay tại nguồn là đủ và không ảnh hưởng luồng khác. */
CREATE OR ALTER PROCEDURE dbo.usp_Packages_GetAvailableByLot
    @LotId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PackageNumber, p.MaterialId, p.WarehouseId, p.BinId, p.LotId,
           p.Quantity, p.Status, p.PurchaseOrderId, p.StockTransferId,
           p.ReceivedAt, p.IssuedAt, p.CreatedAt, p.UpdatedAt, p.RowVersion,
           m.MaterialCode, m.MaterialName,
           w.Code AS WarehouseCode, bin.Code AS BinCode,
           l.LotNumber, l.ReceiptDate AS LotReceiptDate
    FROM dbo.Packages p
    JOIN dbo.MaterialReplicas  m ON m.Id = p.MaterialId
    JOIN dbo.WarehouseReplicas w ON w.Id = p.WarehouseId
    LEFT JOIN dbo.BinReplicas bin ON bin.Id = p.BinId
    LEFT JOIN dbo.InventoryLots l   ON l.Id = p.LotId
    WHERE p.LotId = @LotId
      AND p.Status = N'Available'
      AND NOT EXISTS (
              SELECT 1
              FROM   dbo.PickingScans sc
              WHERE  sc.PackageId = p.Id
                AND  sc.VoidedAt IS NULL
                AND  NOT EXISTS (
                         SELECT 1
                         FROM   dbo.IssueTransactions t
                         WHERE  t.IssueRequestId = sc.IssueRequestId))
    ORDER BY p.PackageNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Packages_GetAvailableForTransfer
    @MaterialId  INT,
    @WarehouseId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PackageNumber, p.MaterialId, p.WarehouseId, p.BinId, p.LotId,
           p.Quantity, p.Status, p.PurchaseOrderId, p.StockTransferId,
           p.ReceivedAt, p.IssuedAt, p.CreatedAt, p.UpdatedAt, p.RowVersion,
           m.MaterialCode, m.MaterialName,
           w.Code AS WarehouseCode, b.Code AS BinCode,
           l.LotNumber, l.ReceiptDate AS LotReceiptDate
    FROM dbo.Packages p WITH (UPDLOCK, ROWLOCK)
    JOIN dbo.MaterialReplicas m          ON m.Id = p.MaterialId
    JOIN dbo.WarehouseReplicas w         ON w.Id = p.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = p.BinId
    JOIN dbo.InventoryLots l      ON l.Id = p.LotId
    WHERE p.MaterialId = @MaterialId
      AND p.WarehouseId = @WarehouseId
      AND p.Status = N'Available'
    ORDER BY l.ReceiptDate, l.Id, p.PackageNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Packages_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PackageNumber, p.MaterialId, p.WarehouseId, p.BinId, p.LotId,
           p.Quantity, p.Status, p.PurchaseOrderId, p.StockTransferId,
           p.ReceivedAt, p.IssuedAt, p.CreatedAt, p.UpdatedAt, p.RowVersion,
           m.MaterialCode, m.MaterialName,
           w.Code AS WarehouseCode, bin.Code AS BinCode,
           l.LotNumber, l.ReceiptDate AS LotReceiptDate
    FROM dbo.Packages p
    JOIN dbo.MaterialReplicas  m ON m.Id = p.MaterialId
    JOIN dbo.WarehouseReplicas w ON w.Id = p.WarehouseId
    LEFT JOIN dbo.BinReplicas bin ON bin.Id = p.BinId
    LEFT JOIN dbo.InventoryLots l   ON l.Id = p.LotId
    WHERE p.Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Packages_GetByNumber
    @PackageNumber NVARCHAR(48)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PackageNumber, p.MaterialId, p.WarehouseId, p.BinId, p.LotId,
           p.Quantity, p.Status, p.PurchaseOrderId, p.StockTransferId,
           p.ReceivedAt, p.IssuedAt, p.CreatedAt, p.UpdatedAt, p.RowVersion,
           m.MaterialCode, m.MaterialName,
           w.Code AS WarehouseCode, bin.Code AS BinCode,
           l.LotNumber, l.ReceiptDate AS LotReceiptDate
    FROM dbo.Packages p
    JOIN dbo.MaterialReplicas  m ON m.Id = p.MaterialId
    JOIN dbo.WarehouseReplicas w ON w.Id = p.WarehouseId
    LEFT JOIN dbo.BinReplicas bin ON bin.Id = p.BinId
    LEFT JOIN dbo.InventoryLots l   ON l.Id = p.LotId
    WHERE p.PackageNumber = @PackageNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Packages_GetByNumberForUpdate
    @PackageNumber NVARCHAR(48)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PackageNumber, p.MaterialId, p.WarehouseId, p.BinId, p.LotId,
           p.Quantity, p.Status, p.PurchaseOrderId, p.StockTransferId,
           p.ReceivedAt, p.IssuedAt, p.CreatedAt, p.UpdatedAt
    FROM   dbo.Packages p WITH (UPDLOCK, ROWLOCK)
    WHERE  p.PackageNumber = @PackageNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Packages_MarkDamaged
    @PackageId INT,
    @Now       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pkg_dmg;

        UPDATE dbo.Packages
        SET    Status    = N'Damaged',
               UpdatedAt = @Now
        WHERE  Id = @PackageId
          AND  Status IN (N'Expected', N'InTransit');

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pkg_dmg;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Packages_ReduceQuantity
    @PackageId        INT,
    @ExpectedQuantity DECIMAL(18,4),
    @Amount           DECIMAL(18,4),
    @Now              DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Packages
    SET    Quantity = Quantity - @Amount,
           Status   = CASE WHEN Quantity - @Amount <= 0 THEN N'Issued' ELSE Status END,
           IssuedAt = CASE WHEN Quantity - @Amount <= 0 THEN @Now ELSE IssuedAt END
    WHERE  Id       = @PackageId
      AND  Status   = N'Available'
      AND  Quantity = @ExpectedQuantity;

    SELECT @@ROWCOUNT;
END
GO

/* ================================================================ PACKAGES == */

CREATE OR ALTER PROCEDURE dbo.usp_Packages_Search
    @MaterialId  INT           = NULL,
    @WarehouseId INT           = NULL,
    @Status      NVARCHAR(16)  = NULL,
    @Search      NVARCHAR(200) = NULL,
    @SortBy      NVARCHAR(64)  = NULL,
    @SortDesc    BIT           = 0,
    @Offset      INT           = 0,
    @PageSize    INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Trimmed NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Like    NVARCHAR(204) = CASE WHEN @Trimmed IS NULL THEN NULL ELSE N'%' + @Trimmed + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'packagenumber', N'materialcode', N'quantity', N'status', N'receivedat')
        SET @SortKey = N'packagenumber';

    SELECT COUNT(1)
    FROM dbo.Packages p
    JOIN dbo.MaterialReplicas m ON m.Id = p.MaterialId
    WHERE (@MaterialId  IS NULL OR p.MaterialId  = @MaterialId)
      AND (@WarehouseId IS NULL OR p.WarehouseId = @WarehouseId)
      AND (@Status      IS NULL OR p.Status      = @Status)
      AND (@Trimmed     IS NULL OR p.PackageNumber LIKE @Like OR m.MaterialCode LIKE @Like);

    SELECT p.Id, p.PackageNumber, p.MaterialId, p.WarehouseId, p.BinId, p.LotId,
           p.Quantity, p.Status, p.PurchaseOrderId, p.StockTransferId,
           p.ReceivedAt, p.IssuedAt, p.CreatedAt, p.UpdatedAt, p.RowVersion,
           m.MaterialCode, m.MaterialName,
           w.Code AS WarehouseCode, bin.Code AS BinCode,
           l.LotNumber, l.ReceiptDate AS LotReceiptDate
    FROM dbo.Packages p
    JOIN dbo.MaterialReplicas  m ON m.Id = p.MaterialId
    JOIN dbo.WarehouseReplicas w ON w.Id = p.WarehouseId
    LEFT JOIN dbo.BinReplicas bin ON bin.Id = p.BinId
    LEFT JOIN dbo.InventoryLots l   ON l.Id = p.LotId
    WHERE (@MaterialId  IS NULL OR p.MaterialId  = @MaterialId)
      AND (@WarehouseId IS NULL OR p.WarehouseId = @WarehouseId)
      AND (@Status      IS NULL OR p.Status      = @Status)
      AND (@Trimmed     IS NULL OR p.PackageNumber LIKE @Like OR m.MaterialCode LIKE @Like)
    ORDER BY
        CASE WHEN @SortKey = N'packagenumber' AND @SortDesc = 0 THEN p.PackageNumber END ASC,
        CASE WHEN @SortKey = N'packagenumber' AND @SortDesc = 1 THEN p.PackageNumber END DESC,
        CASE WHEN @SortKey = N'materialcode'  AND @SortDesc = 0 THEN m.MaterialCode  END ASC,
        CASE WHEN @SortKey = N'materialcode'  AND @SortDesc = 1 THEN m.MaterialCode  END DESC,
        CASE WHEN @SortKey = N'quantity'      AND @SortDesc = 0 THEN p.Quantity      END ASC,
        CASE WHEN @SortKey = N'quantity'      AND @SortDesc = 1 THEN p.Quantity      END DESC,
        CASE WHEN @SortKey = N'status'        AND @SortDesc = 0 THEN p.Status        END ASC,
        CASE WHEN @SortKey = N'status'        AND @SortDesc = 1 THEN p.Status        END DESC,
        CASE WHEN @SortKey = N'receivedat'    AND @SortDesc = 0 THEN p.ReceivedAt    END ASC,
        CASE WHEN @SortKey = N'receivedat'    AND @SortDesc = 1 THEN p.ReceivedAt    END DESC,
        p.PackageNumber ASC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

/* =============================================================================
   53_tablet_manual_entry.sql

   Màn tablet nhập tay số lượng: người ở kho gõ con số thay vì quét QR, backend
   tự quy ra kiện. Nhận hàng mà thùng của nhà cung cấp giao hụt thì số lượng
   của chính kiện ấy phải hạ xuống đúng phần thực nhận — mã kiện không được nói
   dối về cái nó đựng.

   usp_Packages_ReduceQuantity ở file 26 chỉ đụng tới kiện Status = 'Available'
   (đường lấy hàng) và đẩy kiện hết hàng sang 'Issued'. Kiện của đơn mua lúc này
   còn là 'Expected' và đích đến là 'Available', nên cần một SP riêng chứ không
   sửa SP cũ.
   ========================================================================== */

CREATE OR ALTER PROCEDURE dbo.usp_Packages_SetExpectedQuantity
    @PackageId        INT,
    @ExpectedQuantity DECIMAL(18,4),
    @NewQuantity      DECIMAL(18,4),
    @Now              DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    -- Điều kiện số lượng hiện tại nằm trong câu UPDATE: hai tablet cùng sửa một
    -- kiện thì cái thứ hai đổi 0 dòng và biết là mình đã lỡ nhịp.
    UPDATE dbo.Packages
    SET    Quantity  = @NewQuantity,
           UpdatedAt = @Now
    WHERE  Id       = @PackageId
      AND  Status   = N'Expected'
      AND  Quantity = @ExpectedQuantity
      AND  @NewQuantity > 0;

    SELECT @@ROWCOUNT;
END
GO

/* --------------------------------- 5. usp_Packages_Split (Tx) -------------- */
CREATE OR ALTER PROCEDURE dbo.usp_Packages_Split
    @PackageId INT,
    @SplitQty  DECIMAL(18,4),
    @NewBinId  INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranStarted BIT = 0;
    IF @@TRANCOUNT = 0 BEGIN BEGIN TRAN; SET @TranStarted = 1; END

    BEGIN TRY
        DECLARE @Qty DECIMAL(18,4), @Status NVARCHAR(24), @MaterialId INT, @LotId INT,
                @WarehouseId INT, @BinId INT, @PurchaseOrderId INT, @PkgNum NVARCHAR(64);

        SELECT @Qty = Quantity, @Status = Status, @MaterialId = MaterialId, @LotId = LotId,
               @WarehouseId = WarehouseId, @BinId = BinId, @PurchaseOrderId = PurchaseOrderId,
               @PkgNum = PackageNumber
        FROM   dbo.Packages WITH (UPDLOCK)
        WHERE  Id = @PackageId;

        IF @PkgNum IS NULL
            THROW 50001, N'Package not found.', 1;

        IF @Status <> N'Available'
            THROW 50002, N'Only Available packages can be split.', 1;

        IF @SplitQty <= 0 OR @SplitQty >= @Qty
            THROW 50003, N'Split quantity must be greater than 0 and less than the package quantity.', 1;

        DECLARE @ChildNum NVARCHAR(64) = CONCAT(LEFT(@PkgNum, 48), N'-S', RIGHT(CAST(ABS(CHECKSUM(NEWID())) AS NVARCHAR(10)), 4));

        UPDATE dbo.Packages
        SET    Quantity = Quantity - @SplitQty
        WHERE  Id = @PackageId;

        INSERT INTO dbo.Packages
            (PackageNumber, MaterialId, LotId, WarehouseId, BinId, PurchaseOrderId, Quantity, Status, CreatedAt)
        VALUES
            (@ChildNum, @MaterialId, @LotId, @WarehouseId, COALESCE(@NewBinId, @BinId),
             @PurchaseOrderId, @SplitQty, N'Available', SYSUTCDATETIME());

        DECLARE @ChildId INT = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranStarted = 1 COMMIT TRAN;

        SELECT @ChildId AS ChildPackageId,
               @ChildNum AS ChildPackageNumber,
               @SplitQty AS ChildQuantity,
               @Qty - @SplitQty AS RemainingParentQuantity;
    END TRY
    BEGIN CATCH
        IF @TranStarted = 1 AND @@TRANCOUNT > 0 ROLLBACK TRAN;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PickingExceptions_GetByRequest
    @IssueRequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT e.Id, e.IssueRequestId, e.RequestNumber, e.PackageNumber,
           e.ExceptionType, e.ErrorCode, e.Message,
           e.UserId, u.FullName AS UserFullName, e.DeviceId, e.IPAddress, e.CreatedAt
    FROM dbo.PickingExceptionLogs e
    LEFT JOIN dbo.UserReplicas u ON u.Id = e.UserId
    WHERE e.IssueRequestId = @IssueRequestId
    ORDER BY e.Id DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PickingExceptions_Insert
    @IssueRequestId INT           = NULL,
    @RequestNumber  NVARCHAR(32)  = NULL,
    @PackageNumber  NVARCHAR(64)  = NULL,
    @ExceptionType  NVARCHAR(48),
    @ErrorCode      NVARCHAR(48),
    @Message        NVARCHAR(500),
    @UserId         INT           = NULL,
    @DeviceId       NVARCHAR(64)  = NULL,
    @IPAddress      NVARCHAR(64)  = NULL,
    @CreatedAt      DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.PickingExceptionLogs
        (IssueRequestId, RequestNumber, PackageNumber, ExceptionType, ErrorCode, Message,
         UserId, DeviceId, IPAddress, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@IssueRequestId, @RequestNumber, @PackageNumber, @ExceptionType, @ErrorCode, @Message,
         @UserId, @DeviceId, @IPAddress, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_AddIssuedQuantity
    @IssueRequestDetailId INT,
    @Quantity             DECIMAL(18,4)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.PickOrderLines
    SET    IssuedQuantity = IssuedQuantity + @Quantity,
           UpdatedAt      = SYSUTCDATETIME()
    WHERE  Id = @IssueRequestDetailId;

    SELECT @@ROWCOUNT;
END
GO

/* =============================================================================
   58_picking_hold_and_package_quantity.sql

   B7 + B8: ai đang thật sự giữ một kiện.

   Lần quét picking KHÔNG đổi trạng thái kiện — kiện vẫn là Available cho tới
   lúc phiếu hoàn tất. Nên "kiện này đang bị giữ" không đọc được từ trạng thái,
   phải hỏi: có lần quét nào còn hiệu lực, thuộc một phiếu CHƯA xuất xong,
   trỏ vào kiện này không? Phiếu đã xuất xong thì lần quét của nó chỉ còn là
   chứng từ, không giữ gì cả.

   Ba chỗ dưới đây trước bản này đều trả lời sai câu hỏi ấy, mỗi chỗ một kiểu.
   ============================================================================= */

/* ------------------------------------------------------------- B7 --
   Bản số nhiều (usp_Picking_GetActiveScansForPackage) đã loại phiếu đã xuất
   xong, bản số ít thì quên. Hậu quả: kiện bóc lẻ 6 cho một phiếu đã hoàn tất
   thì 4 đơn vị còn lại không phiếu nào quét nổi nữa — hàng nằm trong kho mà
   hệ thống coi như đã có chủ. */
CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetActiveScanForPackage
    @PackageId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT sc.Id, sc.PickingSessionId, sc.IssueRequestId, sc.IssueRequestDetailId, sc.ScanId,
           sc.ScanType, sc.PackageId, sc.MaterialId, sc.LotId, sc.Quantity,
           sc.ScannedByUserId, sc.DeviceId, sc.ClientScannedAt,
           sc.VoidedAt, sc.VoidedByUserId, sc.VoidReason, sc.Note, sc.CreatedAt,
           p.PackageNumber, m.MaterialCode, m.MaterialName, l.LotNumber,
           u.FullName AS ScannedByFullName
    FROM dbo.PickingScans sc
    JOIN dbo.MaterialReplicas m ON m.Id = sc.MaterialId
    JOIN dbo.UserReplicas     u ON u.Id = sc.ScannedByUserId
    LEFT JOIN dbo.Packages      p ON p.Id = sc.PackageId
    LEFT JOIN dbo.InventoryLots l ON l.Id = sc.LotId
    WHERE sc.PackageId = @PackageId
      AND sc.VoidedAt IS NULL
      AND NOT EXISTS (
              SELECT 1
              FROM   dbo.IssueTransactions t
              WHERE  t.IssueRequestId = sc.IssueRequestId);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetActiveScansForPackage
    @PackageId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT sc.Id, sc.PickingSessionId, sc.IssueRequestId, sc.IssueRequestDetailId, sc.ScanId,
           sc.ScanType, sc.PackageId, sc.MaterialId, sc.LotId, sc.Quantity,
           sc.ScannedByUserId, sc.DeviceId, sc.ClientScannedAt,
           sc.VoidedAt, sc.VoidedByUserId, sc.VoidReason, sc.Note, sc.CreatedAt,
           p.PackageNumber, m.MaterialCode, m.MaterialName, l.LotNumber,
           u.FullName AS ScannedByFullName
    FROM dbo.PickingScans sc
    JOIN dbo.MaterialReplicas m ON m.Id = sc.MaterialId
    JOIN dbo.UserReplicas     u ON u.Id = sc.ScannedByUserId
    LEFT JOIN dbo.Packages      p ON p.Id = sc.PackageId
    LEFT JOIN dbo.InventoryLots l ON l.Id = sc.LotId
    WHERE sc.PackageId = @PackageId
      AND sc.VoidedAt IS NULL
      AND NOT EXISTS (
              SELECT 1
              FROM   dbo.IssueTransactions t
              WHERE  t.IssueRequestId = sc.IssueRequestId)
    ORDER BY sc.Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetActiveSession
    @IssueRequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.Id, s.IssueRequestId, s.ClaimedByUserId, s.ClaimedAt, s.ExpiresAt, s.LastScanAt,
           s.ReleasedAt, s.ReleasedByUserId, s.ReleaseType, s.ReleaseReason,
           s.DeviceId, s.CreatedAt,
           u.UserName AS ClaimedByUserName, u.FullName AS ClaimedByFullName,
           r.RequestNumber
    FROM dbo.PickingSessions s
    JOIN dbo.UserReplicas u         ON u.Id = s.ClaimedByUserId
    JOIN dbo.PickOrders r ON r.Id = s.IssueRequestId
    WHERE s.IssueRequestId = @IssueRequestId AND s.ReleasedAt IS NULL;
END
GO

/* ------------------------------- 3. BOARD SP TRẢ THÊM LÝ DO CỦA TỪNG DÒNG */

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetBoardData
    @IssueRequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Phiên lấy hàng gần nhất (ưu tiên phiên đang mở)
    SELECT TOP (1) s.Id, s.IssueRequestId, s.ClaimedByUserId, s.ClaimedAt, s.ExpiresAt, s.LastScanAt,
           s.ReleasedAt, s.ReleasedByUserId, s.ReleaseType, s.ReleaseReason,
           s.DeviceId, s.CreatedAt,
           u.UserName AS ClaimedByUserName, u.FullName AS ClaimedByFullName,
           r.RequestNumber
    FROM dbo.PickingSessions s
    JOIN dbo.UserReplicas u         ON u.Id = s.ClaimedByUserId
    JOIN dbo.PickOrders r ON r.Id = s.IssueRequestId
    WHERE s.IssueRequestId = @IssueRequestId
    ORDER BY CASE WHEN s.ReleasedAt IS NULL THEN 0 ELSE 1 END, s.ClaimedAt DESC, s.Id DESC;

    -- 2. Toàn bộ lần quét (gồm cả lần hủy để hiển thị lịch sử)
    SELECT sc.Id, sc.PickingSessionId, sc.IssueRequestId, sc.IssueRequestDetailId, sc.ScanId,
           sc.ScanType, sc.PackageId, sc.MaterialId, sc.LotId, sc.Quantity,
           sc.ScannedByUserId, sc.DeviceId, sc.ClientScannedAt,
           sc.VoidedAt, sc.VoidedByUserId, sc.VoidReason, sc.Note, sc.CreatedAt,
           p.PackageNumber, m.MaterialCode, m.MaterialName, l.LotNumber,
           u.FullName AS ScannedByFullName
    FROM dbo.PickingScans sc
    JOIN dbo.MaterialReplicas m          ON m.Id = sc.MaterialId
    JOIN dbo.UserReplicas     u          ON u.Id = sc.ScannedByUserId
    LEFT JOIN dbo.Packages      p ON p.Id = sc.PackageId
    LEFT JOIN dbo.InventoryLots l ON l.Id = sc.LotId
    WHERE sc.IssueRequestId = @IssueRequestId
    ORDER BY sc.Id;

    -- 3. Header phiếu xuất (nếu đã hoàn tất)
    DECLARE @TxId INT;
    SELECT @TxId = Id FROM dbo.IssueTransactions WHERE IssueRequestId = @IssueRequestId;

    SELECT t.Id, t.TransactionNumber, t.IssueRequestId, t.WarehouseId, t.IssuedByUserId,
           t.TransactionDate, t.TotalQuantity, t.TotalAmount, t.IsShortClosed, t.ClosingReason,
           t.CreatedAt,
           r.RequestNumber, w.Code AS WarehouseCode, u.FullName AS IssuedByFullName
    FROM dbo.IssueTransactions t
    JOIN dbo.PickOrders r ON r.Id = t.IssueRequestId
    JOIN dbo.WarehouseReplicas    w ON w.Id = t.WarehouseId
    JOIN dbo.UserReplicas         u ON u.Id = t.IssuedByUserId
    WHERE t.Id = @TxId;

    -- 4. Các dòng phiếu xuất
    SELECT tl.Id, tl.IssueTransactionId, tl.IssueRequestDetailId, tl.MaterialId, tl.WarehouseId,
           tl.LotId, tl.BinId, tl.Quantity, tl.UnitCost, tl.UnitPrice, tl.Amount, tl.CreatedAt,
           m.MaterialCode, m.MaterialName, l.LotNumber, l.ReceiptDate AS LotReceiptDate
    FROM dbo.IssueTransactionLines tl
    JOIN dbo.MaterialReplicas      m ON m.Id = tl.MaterialId
    JOIN dbo.InventoryLots  l ON l.Id = tl.LotId
    WHERE tl.IssueTransactionId = @TxId
    ORDER BY m.MaterialCode, l.ReceiptDate, tl.Id;

    -- 5. Tổng hợp từng dòng (ScannedQuantity, AvailableQuantity, NextFifoLotNumber)
    --    kèm lý do thiếu đã chọn cho dòng đó (file 52).
    SELECT
        d.Id AS IssueRequestDetailId,
        ISNULL((
            SELECT SUM(sc.Quantity)
            FROM dbo.PickingScans sc
            WHERE sc.IssueRequestId       = @IssueRequestId
              AND sc.IssueRequestDetailId = d.Id
              AND sc.VoidedAt IS NULL
        ), 0) AS ScannedQuantity,
        ISNULL((
            SELECT b.AvailableQuantity
            FROM dbo.InventoryBalances b
            WHERE b.MaterialId  = d.MaterialId
              AND b.WarehouseId = r.WarehouseId
        ), 0) AS AvailableQuantity,
        CASE WHEN d.FifoRequired = 1 THEN (
            SELECT TOP (1) l.LotNumber
            FROM dbo.InventoryLots l
            WHERE l.MaterialId  = d.MaterialId
              AND l.WarehouseId = r.WarehouseId
              AND l.Status      = N'Active'
              AND (l.OnHandQuantity - l.ReservedQuantity)
                  - ISNULL((
                      SELECT SUM(sc.Quantity)
                      FROM dbo.PickingScans sc
                      WHERE sc.IssueRequestId       = @IssueRequestId
                        AND sc.IssueRequestDetailId = d.Id
                        AND sc.LotId                = l.Id
                        AND sc.VoidedAt IS NULL
                  ), 0) > 0
            ORDER BY l.ReceiptDate, l.Id
        ) ELSE NULL END AS NextFifoLotNumber,
        d.ShortageReasonId,
        sr.Code   AS ShortageReasonCode,
        sr.NameEn AS ShortageReasonName,
        sr.NameVi AS ShortageReasonNameVi
    FROM dbo.PickOrderLines d
    JOIN dbo.PickOrders r           ON r.Id  = d.IssueRequestId
    LEFT JOIN dbo.ShortageReasonReplicas sr   ON sr.Id = d.ShortageReasonId
    WHERE d.IssueRequestId = @IssueRequestId
    ORDER BY d.LineNumber;
END
GO

/* =============================================================================
   67_sp_picking_desktop_tabs.sql
   Mở rộng dbo.usp_Picking_GetDesktopLines hỗ trợ 2 tab cho màn Picking (PC):
   - @Mode = N'Pending': các dòng chưa hoàn tất xuất (GPSApproved, chưa Completed),
     sắp xếp theo PlanIssueDate tăng dần để đơn trễ hạn nổi lên đầu.
   - @Mode = N'Issued':  các dòng đã xuất kho (Completed / có IssueTransactions),
     sắp xếp theo thời điểm xuất mới nhất.

   Bổ sung cột PlanIssueDate = COALESCE(det.RequiredDate, ir.RequiredDate, CAST(ir.RequestDate AS DATE))
   và thông tin phiếu xuất (TransactionNumber, IssuedByFullName, IssuedAt, IssuedQuantity).
   Idempotent.
   ============================================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetDesktopLines
    @Mode NVARCHAR(16) = N'Pending',
    @Top  INT          = 500
AS
BEGIN
    SET NOCOUNT ON;

    IF @Top IS NULL OR @Top <= 0 SET @Top = 500;
    DECLARE @ModeKey NVARCHAR(16) = LOWER(LTRIM(RTRIM(ISNULL(@Mode, N'pending'))));

    IF @ModeKey = N'issued'
    BEGIN
        SELECT TOP (@Top)
            ir.Id                                           AS IssueRequestId,
            ir.RequestNumber,
            d.Code                                          AS DepartmentCode,
            d.Name                                          AS DepartmentName,
            u.FullName                                      AS RequesterFullName,
            w.Code                                          AS WarehouseCode,
            ir.RequestDate,
            COALESCE(det.RequiredDate, ir.RequiredDate, CAST(ir.RequestDate AS DATE))
                                                            AS PlanIssueDate,
            ir.FulfillmentStatus,

            det.Id                                          AS IssueRequestDetailId,
            det.LineNumber,
            det.MaterialId,
            m.MaterialCode,
            m.MaterialName,
            uom.Code                                        AS UomCode,
            m.PackingRequired,
            m.MasterMaterialSize,
            ISNULL(b.OnHandQuantity - b.ReservedQuantity, CAST(0 AS DECIMAL(18, 4)))
                                                            AS AvailableStock,
            det.RequestedQuantity,
            det.IssuedQuantity                              AS ScannedQuantity,
            det.ShortageReasonId,
            sr.Code                                         AS ShortageReasonCode,
            sr.NameEn                                       AS ShortageReasonName,

            CAST(NULL AS INT)                               AS ClaimedByUserId,
            iu.FullName                                     AS ClaimedByFullName,
            CAST(NULL AS DATETIME2(3))                      AS SessionClaimedAt,
            CAST(NULL AS DATETIME2(3))                      AS SessionExpiresAt,
            tx.TransactionDate                              AS PickingDateTime,
            tx.TransactionNumber
        FROM dbo.PickOrders       ir
        JOIN dbo.IssueTransactions   tx  ON tx.IssueRequestId = ir.Id
        JOIN dbo.PickOrderLines det ON det.IssueRequestId = ir.Id
        JOIN dbo.MaterialReplicas           m   ON m.Id   = det.MaterialId
        JOIN dbo.UnitReplicas      uom ON uom.Id = m.UomId
        JOIN dbo.UserReplicas               u   ON u.Id   = ir.RequesterUserId
        JOIN dbo.UserReplicas               iu  ON iu.Id  = tx.IssuedByUserId
        JOIN dbo.DepartmentReplicas         d   ON d.Id   = ir.DepartmentId
        JOIN dbo.WarehouseReplicas          w   ON w.Id   = ir.WarehouseId
        LEFT JOIN dbo.InventoryBalances b
               ON b.MaterialId = det.MaterialId AND b.WarehouseId = ir.WarehouseId
        LEFT JOIN dbo.ShortageReasonReplicas sr ON sr.Id = det.ShortageReasonId
        WHERE ir.FulfillmentStatus = N'Completed'
        ORDER BY tx.TransactionDate DESC, ir.Id DESC, det.LineNumber ASC;
        RETURN;
    END

    SELECT TOP (@Top)
        ir.Id                                           AS IssueRequestId,
        ir.RequestNumber,
        d.Code                                          AS DepartmentCode,
        d.Name                                          AS DepartmentName,
        u.FullName                                      AS RequesterFullName,
        w.Code                                          AS WarehouseCode,
        ir.RequestDate,
        COALESCE(det.RequiredDate, ir.RequiredDate, CAST(ir.RequestDate AS DATE))
                                                        AS PlanIssueDate,
        ir.FulfillmentStatus,

        det.Id                                          AS IssueRequestDetailId,
        det.LineNumber,
        det.MaterialId,
        m.MaterialCode,
        m.MaterialName,
        uom.Code                                        AS UomCode,
        m.PackingRequired,
        m.MasterMaterialSize,
        ISNULL(b.OnHandQuantity - b.ReservedQuantity, CAST(0 AS DECIMAL(18, 4)))
                                                        AS AvailableStock,
        det.RequestedQuantity,
        ISNULL(sc.ScannedQuantity, CAST(0 AS DECIMAL(18, 4)))
                                                        AS ScannedQuantity,
        det.ShortageReasonId,
        sr.Code                                         AS ShortageReasonCode,
        sr.NameEn                                       AS ShortageReasonName,

        s.ClaimedByUserId,
        su.FullName                                     AS ClaimedByFullName,
        s.ClaimedAt                                     AS SessionClaimedAt,
        s.ExpiresAt                                     AS SessionExpiresAt,
        COALESCE(sc.LastScanAt, s.LastScanAt, s.ClaimedAt)
                                                        AS PickingDateTime,
        CAST(NULL AS NVARCHAR(32))                      AS TransactionNumber
    FROM dbo.PickOrders       ir
    JOIN dbo.PickOrderLines det ON det.IssueRequestId = ir.Id
    JOIN dbo.MaterialReplicas           m   ON m.Id   = det.MaterialId
    JOIN dbo.UnitReplicas      uom ON uom.Id = m.UomId
    JOIN dbo.UserReplicas               u   ON u.Id   = ir.RequesterUserId
    JOIN dbo.DepartmentReplicas         d   ON d.Id   = ir.DepartmentId
    JOIN dbo.WarehouseReplicas          w   ON w.Id   = ir.WarehouseId
    LEFT JOIN dbo.InventoryBalances b
           ON b.MaterialId = det.MaterialId AND b.WarehouseId = ir.WarehouseId
    LEFT JOIN dbo.ShortageReasonReplicas sr ON sr.Id = det.ShortageReasonId
    OUTER APPLY (
        SELECT
            ISNULL(SUM(x.Quantity), CAST(0 AS DECIMAL(18, 4))) AS ScannedQuantity,
            MAX(x.CreatedAt)                                   AS LastScanAt
        FROM dbo.PickingScans x
        WHERE x.IssueRequestDetailId = det.Id
          AND x.VoidedAt IS NULL
    ) sc
    OUTER APPLY (
        SELECT TOP (1)
            ps.ClaimedByUserId,
            ps.ClaimedAt,
            ps.LastScanAt,
            ps.ExpiresAt
        FROM dbo.PickingSessions ps
        WHERE ps.IssueRequestId = ir.Id
          AND ps.ReleasedAt IS NULL
        ORDER BY ps.ClaimedAt DESC, ps.Id DESC
    ) s
    LEFT JOIN dbo.UserReplicas su ON su.Id = s.ClaimedByUserId
    WHERE ir.ApprovalStatus    = N'GPSApproved'
      AND ir.FulfillmentStatus <> N'Completed'
    ORDER BY
        COALESCE(det.RequiredDate, ir.RequiredDate, CAST(ir.RequestDate AS DATE)) ASC,
        ir.Id ASC,
        det.LineNumber ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetExpiredSessions
    @AsOf  DATETIME2(3),
    @Limit INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (@Limit) s.Id, s.IssueRequestId, s.ClaimedByUserId, s.ClaimedAt, s.ExpiresAt,
           s.LastScanAt, s.ReleasedAt, s.DeviceId, s.CreatedAt,
           u.UserName AS ClaimedByUserName, u.FullName AS ClaimedByFullName,
           r.RequestNumber
    FROM dbo.PickingSessions s
    JOIN dbo.UserReplicas u         ON u.Id = s.ClaimedByUserId
    JOIN dbo.PickOrders r ON r.Id = s.IssueRequestId
    WHERE s.ReleasedAt IS NULL AND s.ExpiresAt <= @AsOf
    ORDER BY s.ExpiresAt;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetLatestSession
    @IssueRequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (1) s.Id, s.IssueRequestId, s.ClaimedByUserId, s.ClaimedAt, s.ExpiresAt, s.LastScanAt,
           s.ReleasedAt, s.ReleasedByUserId, s.ReleaseType, s.ReleaseReason,
           s.DeviceId, s.CreatedAt,
           u.UserName AS ClaimedByUserName, u.FullName AS ClaimedByFullName,
           r.RequestNumber
    FROM dbo.PickingSessions s
    JOIN dbo.UserReplicas u         ON u.Id = s.ClaimedByUserId
    JOIN dbo.PickOrders r ON r.Id = s.IssueRequestId
    WHERE s.IssueRequestId = @IssueRequestId
    ORDER BY CASE WHEN s.ReleasedAt IS NULL THEN 0 ELSE 1 END, s.ClaimedAt DESC, s.Id DESC;
END
GO

/* =============================================================================
   56_picking_queue.sql
   Hàng chờ lấy hàng cho màn Picking (PC).

   Màn PC trước đây dùng chung danh sách yêu cầu xuất, nên không biết phiếu đã
   lấy được bao nhiêu và ai đang giữ — phải mở từng phiếu mới thấy. SP này trả
   thẳng tiến độ (TotalScanned/TotalRequested) và phiên đang mở của mỗi phiếu,
   để người ở bàn nhìn danh sách là biết chọn phiếu nào.
   Idempotent.
   ============================================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetQueue
    @Top INT = 200
AS
BEGIN
    SET NOCOUNT ON;

    IF @Top IS NULL OR @Top <= 0 SET @Top = 200;

    SELECT TOP (@Top)
        ir.Id,
        ir.RequestNumber,
        u.FullName  AS RequesterFullName,
        d.Code      AS DepartmentCode,
        d.Name      AS DepartmentName,
        w.Code      AS WarehouseCode,
        ir.RequestDate,
        ir.Purpose,
        ir.FulfillmentStatus,
        agg.LineCount,
        agg.TotalRequested,
        agg.TotalScanned,
        agg.ShortLineCount,
        agg.SettledShortLineCount,
        s.ClaimedByUserId,
        su.FullName AS ClaimedByFullName,
        s.ExpiresAt AS SessionExpiresAt
    FROM dbo.PickOrders ir
    JOIN dbo.UserReplicas       u ON u.Id = ir.RequesterUserId
    JOIN dbo.DepartmentReplicas d ON d.Id = ir.DepartmentId
    JOIN dbo.WarehouseReplicas  w ON w.Id = ir.WarehouseId
    OUTER APPLY (
        /* Tiến độ của phiếu = tổng số đã quét/đã gõ trên từng dòng, bỏ lần đã hủy. */
        SELECT
            COUNT(1)                                AS LineCount,
            ISNULL(SUM(det.RequestedQuantity), 0)   AS TotalRequested,
            ISNULL(SUM(x.Scanned), 0)               AS TotalScanned,
            /* Phiếu không có dòng nào thì SUM trả NULL, và client đọc số nguyên
               sẽ gãy ngay ở dòng đó — đếm 0 mới đúng nghĩa "không có dòng thiếu". */
            ISNULL(SUM(CASE WHEN x.Scanned < det.RequestedQuantity THEN 1 ELSE 0 END), 0)
                                                    AS ShortLineCount,
            ISNULL(SUM(CASE WHEN x.Scanned < det.RequestedQuantity
                             AND det.ShortageReasonId IS NOT NULL THEN 1 ELSE 0 END), 0)
                                                    AS SettledShortLineCount
        FROM dbo.PickOrderLines det
        CROSS APPLY (
            SELECT ISNULL((
                SELECT SUM(sc.Quantity)
                FROM dbo.PickingScans sc
                WHERE sc.IssueRequestDetailId = det.Id
                  AND sc.VoidedAt IS NULL
            ), 0) AS Scanned
        ) x
        WHERE det.IssueRequestId = ir.Id
    ) agg
    OUTER APPLY (
        /* Phiên đang mở, nếu có: tên người giữ phiếu hiện lên ngay ở danh sách. */
        SELECT TOP (1) ps.ClaimedByUserId, ps.ExpiresAt
        FROM dbo.PickingSessions ps
        WHERE ps.IssueRequestId = ir.Id
          AND ps.ReleasedAt IS NULL
        ORDER BY ps.ClaimedAt DESC, ps.Id DESC
    ) s
    LEFT JOIN dbo.UserReplicas su ON su.Id = s.ClaimedByUserId
    WHERE ir.ApprovalStatus    = N'GPSApproved'
      AND ir.FulfillmentStatus <> N'Completed'
    ORDER BY ir.RequestDate, ir.Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetScanById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT sc.Id, sc.PickingSessionId, sc.IssueRequestId, sc.IssueRequestDetailId, sc.ScanId,
           sc.ScanType, sc.PackageId, sc.MaterialId, sc.LotId, sc.Quantity,
           sc.ScannedByUserId, sc.DeviceId, sc.ClientScannedAt,
           sc.VoidedAt, sc.VoidedByUserId, sc.VoidReason, sc.Note, sc.CreatedAt,
           p.PackageNumber, m.MaterialCode, m.MaterialName, l.LotNumber,
           u.FullName AS ScannedByFullName
    FROM dbo.PickingScans sc
    JOIN dbo.MaterialReplicas m ON m.Id = sc.MaterialId
    JOIN dbo.UserReplicas     u ON u.Id = sc.ScannedByUserId
    LEFT JOIN dbo.Packages      p ON p.Id = sc.PackageId
    LEFT JOIN dbo.InventoryLots l ON l.Id = sc.LotId
    WHERE sc.Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetScanByScanId
    @ScanId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT sc.Id, sc.PickingSessionId, sc.IssueRequestId, sc.IssueRequestDetailId, sc.ScanId,
           sc.ScanType, sc.PackageId, sc.MaterialId, sc.LotId, sc.Quantity,
           sc.ScannedByUserId, sc.DeviceId, sc.ClientScannedAt,
           sc.VoidedAt, sc.VoidedByUserId, sc.VoidReason, sc.Note, sc.CreatedAt,
           p.PackageNumber, m.MaterialCode, m.MaterialName, l.LotNumber,
           u.FullName AS ScannedByFullName
    FROM dbo.PickingScans sc
    JOIN dbo.MaterialReplicas m ON m.Id = sc.MaterialId
    JOIN dbo.UserReplicas     u ON u.Id = sc.ScannedByUserId
    LEFT JOIN dbo.Packages      p ON p.Id = sc.PackageId
    LEFT JOIN dbo.InventoryLots l ON l.Id = sc.LotId
    WHERE sc.ScanId = @ScanId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetScans
    @IssueRequestId INT,
    @IncludeVoided  BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    SELECT sc.Id, sc.PickingSessionId, sc.IssueRequestId, sc.IssueRequestDetailId, sc.ScanId,
           sc.ScanType, sc.PackageId, sc.MaterialId, sc.LotId, sc.Quantity,
           sc.ScannedByUserId, sc.DeviceId, sc.ClientScannedAt,
           sc.VoidedAt, sc.VoidedByUserId, sc.VoidReason, sc.Note, sc.CreatedAt,
           p.PackageNumber, m.MaterialCode, m.MaterialName, l.LotNumber,
           u.FullName AS ScannedByFullName
    FROM dbo.PickingScans sc
    JOIN dbo.MaterialReplicas m ON m.Id = sc.MaterialId
    JOIN dbo.UserReplicas     u ON u.Id = sc.ScannedByUserId
    LEFT JOIN dbo.Packages      p ON p.Id = sc.PackageId
    LEFT JOIN dbo.InventoryLots l ON l.Id = sc.LotId
    WHERE sc.IssueRequestId = @IssueRequestId
      AND (@IncludeVoided = 1 OR sc.VoidedAt IS NULL)
    ORDER BY sc.Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetSessionById
    @SessionId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.Id, s.IssueRequestId, s.ClaimedByUserId, s.ClaimedAt, s.ExpiresAt, s.LastScanAt,
           s.ReleasedAt, s.ReleasedByUserId, s.ReleaseType, s.ReleaseReason,
           s.DeviceId, s.CreatedAt,
           u.UserName AS ClaimedByUserName, u.FullName AS ClaimedByFullName,
           r.RequestNumber
    FROM dbo.PickingSessions s
    JOIN dbo.UserReplicas u         ON u.Id = s.ClaimedByUserId
    JOIN dbo.PickOrders r ON r.Id = s.IssueRequestId
    WHERE s.Id = @SessionId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetSessionForUpdate
    @SessionId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.Id, s.IssueRequestId, s.ClaimedByUserId, s.ClaimedAt, s.ExpiresAt, s.LastScanAt,
           s.ReleasedAt, s.ReleasedByUserId, s.ReleaseType, s.ReleaseReason, s.DeviceId, s.CreatedAt
    FROM   dbo.PickingSessions s WITH (UPDLOCK, ROWLOCK)
    WHERE  s.Id = @SessionId;
END
GO

/* Gom Header + Lines của phiếu xuất vào 1 round-trip (Phương án B). */
CREATE OR ALTER PROCEDURE dbo.usp_Picking_GetTransactionByRequest
    @IssueRequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TxId INT;
    SELECT @TxId = Id FROM dbo.IssueTransactions WHERE IssueRequestId = @IssueRequestId;

    SELECT t.Id, t.TransactionNumber, t.IssueRequestId, t.WarehouseId, t.IssuedByUserId,
           t.TransactionDate, t.TotalQuantity, t.TotalAmount, t.IsShortClosed, t.ClosingReason,
           t.CreatedAt,
           r.RequestNumber, w.Code AS WarehouseCode, u.FullName AS IssuedByFullName
    FROM dbo.IssueTransactions t
    JOIN dbo.PickOrders r ON r.Id = t.IssueRequestId
    JOIN dbo.WarehouseReplicas    w ON w.Id = t.WarehouseId
    JOIN dbo.UserReplicas         u ON u.Id = t.IssuedByUserId
    WHERE t.Id = @TxId;

    SELECT tl.Id, tl.IssueTransactionId, tl.IssueRequestDetailId, tl.MaterialId, tl.WarehouseId,
           tl.LotId, tl.BinId, tl.Quantity, tl.UnitCost, tl.UnitPrice, tl.Amount, tl.CreatedAt,
           m.MaterialCode, m.MaterialName, l.LotNumber, l.ReceiptDate AS LotReceiptDate
    FROM dbo.IssueTransactionLines tl
    JOIN dbo.MaterialReplicas      m ON m.Id = tl.MaterialId
    JOIN dbo.InventoryLots  l ON l.Id = tl.LotId
    WHERE tl.IssueTransactionId = @TxId
    ORDER BY m.MaterialCode, l.ReceiptDate, tl.Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_InsertScan
    @PickingSessionId     INT,
    @IssueRequestId       INT,
    @IssueRequestDetailId INT,
    @ScanId               UNIQUEIDENTIFIER,
    @ScanType             NVARCHAR(16),
    @PackageId            INT           = NULL,
    @MaterialId           INT,
    @LotId                INT           = NULL,
    @Quantity             DECIMAL(18,4),
    @ScannedByUserId      INT,
    @DeviceId             NVARCHAR(64)  = NULL,
    @ClientScannedAt      DATETIME2(3)  = NULL,
    @Note                 NVARCHAR(500) = NULL,
    @CreatedAt            DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.PickingScans
        (PickingSessionId, IssueRequestId, IssueRequestDetailId, ScanId, ScanType,
         PackageId, MaterialId, LotId, Quantity, ScannedByUserId, DeviceId,
         ClientScannedAt, Note, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@PickingSessionId, @IssueRequestId, @IssueRequestDetailId, @ScanId, @ScanType,
         @PackageId, @MaterialId, @LotId, @Quantity, @ScannedByUserId, @DeviceId,
         @ClientScannedAt, @Note, @CreatedAt);
END
GO

/* ================================================================= PICKING == */

CREATE OR ALTER PROCEDURE dbo.usp_Picking_InsertSession
    @IssueRequestId  INT,
    @ClaimedByUserId INT,
    @ClaimedAt       DATETIME2(3),
    @ExpiresAt       DATETIME2(3),
    @DeviceId        NVARCHAR(64) = NULL,
    @CreatedAt       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.PickingSessions
        (IssueRequestId, ClaimedByUserId, ClaimedAt, ExpiresAt, DeviceId, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@IssueRequestId, @ClaimedByUserId, @ClaimedAt, @ExpiresAt, @DeviceId, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_InsertTransaction
    @TransactionNumber NVARCHAR(32),
    @IssueRequestId    INT,
    @WarehouseId       INT,
    @IssuedByUserId    INT,
    @TransactionDate   DATETIME2(3),
    @TotalQuantity     DECIMAL(18,4),
    @TotalAmount       DECIMAL(18,2),
    @IsShortClosed     BIT,
    @ClosingReason     NVARCHAR(500) = NULL,
    @CreatedAt         DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.IssueTransactions
        (TransactionNumber, IssueRequestId, WarehouseId, IssuedByUserId, TransactionDate,
         TotalQuantity, TotalAmount, IsShortClosed, ClosingReason, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@TransactionNumber, @IssueRequestId, @WarehouseId, @IssuedByUserId, @TransactionDate,
         @TotalQuantity, @TotalAmount, @IsShortClosed, @ClosingReason, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_InsertTransactionLine
    @IssueTransactionId   INT,
    @IssueRequestDetailId INT,
    @MaterialId           INT,
    @WarehouseId          INT,
    @LotId                INT,
    @BinId                INT           = NULL,
    @Quantity             DECIMAL(18,4),
    @UnitCost             DECIMAL(18,2),
    @UnitPrice            DECIMAL(18,2),
    @Amount               DECIMAL(18,2),
    @CreatedAt            DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.IssueTransactionLines
        (IssueTransactionId, IssueRequestDetailId, MaterialId, WarehouseId, LotId, BinId,
         Quantity, UnitCost, UnitPrice, Amount, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@IssueTransactionId, @IssueRequestDetailId, @MaterialId, @WarehouseId, @LotId, @BinId,
         @Quantity, @UnitCost, @UnitPrice, @Amount, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_ReleaseSession
    @SessionId        INT,
    @ReleaseType      NVARCHAR(16),
    @ReleasedByUserId INT           = NULL,
    @Reason           NVARCHAR(500) = NULL,
    @ReleasedAt       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.PickingSessions
    SET    ReleasedAt       = @ReleasedAt,
           ReleasedByUserId = @ReleasedByUserId,
           ReleaseType      = @ReleaseType,
           ReleaseReason    = @Reason,
           UpdatedAt        = SYSUTCDATETIME()
    WHERE  Id = @SessionId AND ReleasedAt IS NULL;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_TouchSession
    @SessionId  INT,
    @LastScanAt DATETIME2(3),
    @ExpiresAt  DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.PickingSessions
    SET    LastScanAt = @LastScanAt,
           ExpiresAt  = @ExpiresAt,
           UpdatedAt  = SYSUTCDATETIME()
    WHERE  Id = @SessionId AND ReleasedAt IS NULL;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_UpdateTransactionTotals
    @TransactionId INT,
    @TotalQuantity DECIMAL(18,4),
    @TotalAmount   DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.IssueTransactions
    SET    TotalQuantity = @TotalQuantity,
           TotalAmount   = @TotalAmount
    WHERE  Id = @TransactionId;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Picking_VoidScan
    @ScanId         INT,
    @VoidedByUserId INT,
    @Reason         NVARCHAR(500),
    @VoidedAt       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.PickingScans
    SET    VoidedAt       = @VoidedAt,
           VoidedByUserId = @VoidedByUserId,
           VoidReason     = @Reason
    WHERE  Id = @ScanId AND VoidedAt IS NULL;

    SELECT @@ROWCOUNT;
END
GO

