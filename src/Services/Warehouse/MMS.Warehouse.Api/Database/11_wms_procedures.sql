SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Iqc_Search
    @WarehouseId INT          = NULL,
    @Status      NVARCHAR(24) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT i.Id,
           i.InspectionNumber,
           i.InboundRequestId,
           i.PurchaseOrderId,
           i.MaterialId,
           m.MaterialCode,
           m.MaterialName,
           u.Code AS UomCode,
           i.LotId,
           i.PackageId,
           p.PackageNumber,
           i.WarehouseId,
           w.Code AS WarehouseCode,
           w.Name AS WarehouseName,
           i.InspectedQty,
           i.PassedQty,
           i.RejectedQty,
           i.ScrapQty,
           i.Status,
           i.DefectReason,
           iu.FullName AS InspectorFullName,
           i.InspectedAt,
           i.Notes,
           i.CreatedAt
    FROM   dbo.IqcInspections i
    JOIN   dbo.MaterialReplicas m      ON m.Id = i.MaterialId
    JOIN   dbo.UnitReplicas u ON u.Id = m.UomId
    JOIN   dbo.WarehouseReplicas w     ON w.Id = i.WarehouseId
    LEFT JOIN dbo.Packages p    ON p.Id = i.PackageId
    LEFT JOIN dbo.UserReplicas iu      ON iu.Id = i.InspectorUserId
    WHERE  (@WarehouseId IS NULL OR i.WarehouseId = @WarehouseId)
      AND  (@Status IS NULL OR i.Status = @Status)
    ORDER BY
        CASE i.Status WHEN N'Pending' THEN 1 WHEN N'InProgress' THEN 2 ELSE 3 END,
        i.CreatedAt DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Iqc_Create
    @WarehouseId      INT,
    @MaterialId       INT,
    @InspectedQty     DECIMAL(18,4),
    @InboundRequestId INT           = NULL,
    @PurchaseOrderId  INT           = NULL,
    @LotId            INT           = NULL,
    @PackageId        INT           = NULL,
    @Notes            NVARCHAR(1000)= NULL,
    @CreatedByUserId  INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.WarehouseReplicas WHERE Id = @WarehouseId)
        THROW 50001, N'Warehouse not found.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.MaterialReplicas WHERE Id = @MaterialId)
        THROW 50001, N'Material not found.', 1;
    IF @PackageId IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM dbo.Packages
        WHERE Id = @PackageId AND MaterialId = @MaterialId AND WarehouseId = @WarehouseId AND Status = N'Available')
        THROW 50002, N'The package is not available in this warehouse for this material.', 1;

    DECLARE @Seq INT = ISNULL((SELECT MAX(Id) FROM dbo.IqcInspections WITH (UPDLOCK, HOLDLOCK)), 0) + 1;
    DECLARE @Num NVARCHAR(32) = CONCAT(N'IQC-', FORMAT(SYSUTCDATETIME(), 'yyyyMM'), N'-', RIGHT(CONCAT(N'0000', @Seq), 4));

    INSERT INTO dbo.IqcInspections
        (InspectionNumber, InboundRequestId, PurchaseOrderId, MaterialId, LotId, PackageId, WarehouseId,
         InspectedQty, Status, Notes, CreatedByUserId)
    VALUES
        (@Num, @InboundRequestId, @PurchaseOrderId, @MaterialId, @LotId, @PackageId, @WarehouseId,
         @InspectedQty, N'Pending', @Notes, @CreatedByUserId);

    IF @PackageId IS NOT NULL
    BEGIN
        UPDATE dbo.Packages SET Status = N'Quarantine' WHERE Id = @PackageId;
    END

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Iqc_Complete
    @Id              INT,
    @PassedQty       DECIMAL(18,4),
    @RejectedQty     DECIMAL(18,4),
    @ScrapQty        DECIMAL(18,4),
    @DefectReason    NVARCHAR(500)  = NULL,
    @Notes           NVARCHAR(1000) = NULL,
    @InspectorUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranStarted BIT = 0;
    IF @@TRANCOUNT = 0 BEGIN BEGIN TRAN; SET @TranStarted = 1; END

    BEGIN TRY
        DECLARE @WarehouseId INT, @MaterialId INT, @LotId INT, @PackageId INT, @InspectedQty DECIMAL(18,4), @CurStatus NVARCHAR(24);
        SELECT @WarehouseId = WarehouseId, @MaterialId = MaterialId, @LotId = LotId,
               @PackageId = PackageId, @InspectedQty = InspectedQty, @CurStatus = Status
        FROM   dbo.IqcInspections WITH (UPDLOCK)
        WHERE  Id = @Id;

        IF @WarehouseId IS NULL
            THROW 50001, N'IQC inspection not found.', 1;

        IF @CurStatus NOT IN (N'Pending', N'InProgress')
            THROW 50002, N'IQC inspection has already been completed.', 1;

        IF @PassedQty < 0 OR @RejectedQty < 0 OR @ScrapQty < 0
            THROW 50003, N'Quantities cannot be negative.', 1;

        IF @PassedQty + @RejectedQty + @ScrapQty > @InspectedQty
            THROW 50003, N'Sum of Passed + Rejected + Scrap exceeds Inspected quantity.', 1;

        DECLARE @NewStatus NVARCHAR(24) = CASE
            WHEN @PassedQty >= @InspectedQty THEN N'Passed'
            WHEN @PassedQty > 0 THEN N'PartiallyPassed'
            ELSE N'Failed'
        END;

        UPDATE dbo.IqcInspections
        SET    PassedQty       = @PassedQty,
               RejectedQty     = @RejectedQty,
               ScrapQty        = @ScrapQty,
               Status          = @NewStatus,
               DefectReason    = @DefectReason,
               Notes           = COALESCE(@Notes, Notes),
               InspectorUserId = @InspectorUserId,
               InspectedAt     = SYSUTCDATETIME()
        WHERE  Id = @Id;

        IF @PassedQty > 0
        BEGIN
            DECLARE @FromBinId INT = (
                SELECT TOP 1 Id FROM dbo.BinReplicas
                WHERE WarehouseId = @WarehouseId AND BinPurpose IN (N'Quarantine', N'Receiving') AND IsActive = 1
                ORDER BY CASE BinPurpose WHEN N'Quarantine' THEN 1 ELSE 2 END, Id
            );
            DECLARE @ToBinId INT = (
                SELECT TOP 1 COALESCE(m.DefaultBinId, b.Id)
                FROM dbo.MaterialReplicas m
                OUTER APPLY (
                    SELECT TOP 1 Id FROM dbo.BinReplicas
                    WHERE WarehouseId = @WarehouseId AND BinPurpose = N'Storage' AND IsActive = 1
                    ORDER BY Id
                ) b
                WHERE m.Id = @MaterialId
            );

            DECLARE @PaSeq INT = ISNULL((SELECT MAX(Id) FROM dbo.PutAwayTasks WITH (UPDLOCK, HOLDLOCK)), 0) + 1;
            DECLARE @PaNum NVARCHAR(32) = CONCAT(N'PA-', FORMAT(SYSUTCDATETIME(), 'yyyyMM'), N'-', RIGHT(CONCAT(N'0000', @PaSeq), 4));

            INSERT INTO dbo.PutAwayTasks
                (TaskNumber, IqcInspectionId, MaterialId, LotId, PackageId, WarehouseId,
                 FromBinId, ToBinId, PlannedQty, Status, Notes)
            VALUES
                (@PaNum, @Id, @MaterialId, @LotId, @PackageId, @WarehouseId,
                 @FromBinId, @ToBinId, @PassedQty, N'Pending', N'Auto-generated from IQC pass');
        END

        IF @PackageId IS NOT NULL AND @PassedQty = 0
        BEGIN
            DECLARE @NgBinId INT = (
                SELECT TOP 1 Id FROM dbo.BinReplicas
                WHERE WarehouseId = @WarehouseId AND BinPurpose = N'NG_Scrap' AND IsActive = 1
                ORDER BY Id
            );
            UPDATE dbo.Packages
            SET Status = N'Damaged', BinId = COALESCE(@NgBinId, BinId)
            WHERE Id = @PackageId;
        END

        IF @TranStarted = 1 COMMIT TRAN;
        SELECT @NewStatus AS Status;
    END TRY
    BEGIN CATCH
        IF @TranStarted = 1 AND @@TRANCOUNT > 0 ROLLBACK TRAN;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PutAway_Search
    @WarehouseId INT          = NULL,
    @Status      NVARCHAR(24) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT t.Id,
           t.TaskNumber,
           t.IqcInspectionId,
           t.MaterialId,
           m.MaterialCode,
           m.MaterialName,
           u.Code AS UomCode,
           t.LotId,
           t.PackageId,
           p.PackageNumber,
           t.WarehouseId,
           w.Code AS WarehouseCode,
           t.FromBinId,
           fb.Code AS FromBinCode,
           t.ToBinId,
           tb.Code AS ToBinCode,
           t.PlannedQty,
           t.MovedQty,
           t.Status,
           cu.FullName AS CompletedByFullName,
           t.CompletedAt,
           t.Notes,
           t.CreatedAt
    FROM   dbo.PutAwayTasks t
    JOIN   dbo.MaterialReplicas m        ON m.Id = t.MaterialId
    JOIN   dbo.UnitReplicas u   ON u.Id = m.UomId
    JOIN   dbo.WarehouseReplicas w       ON w.Id = t.WarehouseId
    LEFT JOIN dbo.Packages p      ON p.Id = t.PackageId
    LEFT JOIN dbo.BinReplicas fb ON fb.Id = t.FromBinId
    LEFT JOIN dbo.BinReplicas tb ON tb.Id = t.ToBinId
    LEFT JOIN dbo.UserReplicas cu        ON cu.Id = t.CompletedById
    WHERE  (@WarehouseId IS NULL OR t.WarehouseId = @WarehouseId)
      AND  (@Status IS NULL OR t.Status = @Status)
    ORDER BY
        CASE t.Status WHEN N'Pending' THEN 1 ELSE 2 END,
        t.CreatedAt DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PutAway_Complete
    @Id            INT,
    @ToBinId       INT,
    @MovedQty      DECIMAL(18,4),
    @ScanId        UNIQUEIDENTIFIER = NULL,
    @CompletedById INT,
    @Notes         NVARCHAR(500)    = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranStarted BIT = 0;
    IF @@TRANCOUNT = 0 BEGIN BEGIN TRAN; SET @TranStarted = 1; END

    BEGIN TRY
        IF @ScanId IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.PutAwayTasks WHERE ScanId = @ScanId)
        BEGIN
            IF @TranStarted = 1 COMMIT TRAN;
            SELECT N'Completed' AS Status;
            RETURN;
        END

        DECLARE @PackageId INT, @LotId INT, @CurStatus NVARCHAR(24), @PlannedQty DECIMAL(18,4);
        SELECT @PackageId = PackageId, @LotId = LotId, @CurStatus = Status, @PlannedQty = PlannedQty
        FROM   dbo.PutAwayTasks WITH (UPDLOCK)
        WHERE  Id = @Id;

        IF @CurStatus IS NULL
            THROW 50001, N'Put-away task not found.', 1;

        IF @CurStatus <> N'Pending'
            THROW 50002, N'Put-away task is already completed or cancelled.', 1;

        IF @MovedQty <= 0 OR @MovedQty > @PlannedQty
            THROW 50003, N'Moved quantity must be between 0 and Planned quantity.', 1;

        IF NOT EXISTS (
            SELECT 1 FROM dbo.PutAwayTasks x JOIN dbo.BinReplicas b ON b.WarehouseId = x.WarehouseId
            WHERE x.Id = @Id AND b.Id = @ToBinId AND b.IsActive = 1)
            THROW 50003, N'The target bin does not belong to this warehouse or is inactive.', 1;

        UPDATE dbo.PutAwayTasks
        SET    ToBinId       = @ToBinId,
               MovedQty      = @MovedQty,
               Status        = N'Completed',
               ScanId        = @ScanId,
               CompletedById = @CompletedById,
               CompletedAt   = SYSUTCDATETIME(),
               Notes         = COALESCE(@Notes, Notes)
        WHERE  Id = @Id;

        IF @PackageId IS NOT NULL
        BEGIN
            UPDATE dbo.Packages
            SET BinId = @ToBinId, Status = N'Available'
            WHERE Id = @PackageId;
        END

        IF @LotId IS NOT NULL
        BEGIN
            UPDATE dbo.InventoryLots
            SET BinId = @ToBinId
            WHERE Id = @LotId;
        END

        IF @TranStarted = 1 COMMIT TRAN;
        SELECT N'Completed' AS Status;
    END TRY
    BEGIN CATCH
        IF @TranStarted = 1 AND @@TRANCOUNT > 0 ROLLBACK TRAN;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_VendorReturns_Search
    @WarehouseId INT          = NULL,
    @SupplierId  INT          = NULL,
    @Status      NVARCHAR(24) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT r.Id,
           r.ReturnNumber,
           r.SupplierId,
           s.Code AS SupplierCode,
           s.Name AS SupplierName,
           r.WarehouseId,
           w.Code AS WarehouseCode,
           w.Name AS WarehouseName,
           r.SourceInboundRequestId,
           r.SourceIqcId,
           r.Status,
           r.Reason,
           r.TotalQuantity,
           r.TotalAmount,
           r.Notes,
           cu.FullName AS CreatedByFullName,
           au.FullName AS ApprovedByFullName,
           r.ApprovedAt,
           r.DispatchedAt,
           r.CompletedAt,
           r.CreatedAt
    FROM   dbo.VendorReturns r
    JOIN   dbo.SupplierReplicas s  ON s.Id = r.SupplierId
    JOIN   dbo.WarehouseReplicas w ON w.Id = r.WarehouseId
    JOIN   dbo.UserReplicas cu     ON cu.Id = r.CreatedByUserId
    LEFT JOIN dbo.UserReplicas au  ON au.Id = r.ApprovedByUserId
    WHERE  (@WarehouseId IS NULL OR r.WarehouseId = @WarehouseId)
      AND  (@SupplierId  IS NULL OR r.SupplierId = @SupplierId)
      AND  (@Status      IS NULL OR r.Status = @Status)
    ORDER BY r.CreatedAt DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_VendorReturns_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT r.Id,
           r.ReturnNumber,
           r.SupplierId,
           s.Code AS SupplierCode,
           s.Name AS SupplierName,
           r.WarehouseId,
           w.Code AS WarehouseCode,
           w.Name AS WarehouseName,
           r.SourceInboundRequestId,
           r.SourceIqcId,
           r.Status,
           r.Reason,
           r.TotalQuantity,
           r.TotalAmount,
           r.Notes,
           cu.FullName AS CreatedByFullName,
           au.FullName AS ApprovedByFullName,
           r.ApprovedAt,
           r.DispatchedAt,
           r.CompletedAt,
           r.CreatedAt
    FROM   dbo.VendorReturns r
    JOIN   dbo.SupplierReplicas s  ON s.Id = r.SupplierId
    JOIN   dbo.WarehouseReplicas w ON w.Id = r.WarehouseId
    JOIN   dbo.UserReplicas cu     ON cu.Id = r.CreatedByUserId
    LEFT JOIN dbo.UserReplicas au  ON au.Id = r.ApprovedByUserId
    WHERE  r.Id = @Id;

    SELECT d.Id,
           d.VendorReturnId,
           d.LineNumber,
           d.MaterialId,
           m.MaterialCode,
           m.MaterialName,
           u.Code AS UomCode,
           d.LotId,
           d.PackageId,
           p.PackageNumber,
           d.FromBinId,
           b.Code AS FromBinCode,
           d.ReturnQuantity,
           d.UnitCost,
           d.LineAmount,
           d.Reason
    FROM   dbo.VendorReturnDetails d
    JOIN   dbo.MaterialReplicas m        ON m.Id = d.MaterialId
    JOIN   dbo.UnitReplicas u   ON u.Id = m.UomId
    LEFT JOIN dbo.Packages p      ON p.Id = d.PackageId
    LEFT JOIN dbo.BinReplicas b ON b.Id = d.FromBinId
    WHERE  d.VendorReturnId = @Id
    ORDER BY d.LineNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_VendorReturns_Create
    @SupplierId             INT,
    @WarehouseId            INT,
    @Reason                 NVARCHAR(500),
    @SourceInboundRequestId INT            = NULL,
    @SourceIqcId            INT            = NULL,
    @Notes                  NVARCHAR(1000) = NULL,
    @CreatedByUserId        INT
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.WarehouseReplicas WHERE Id = @WarehouseId)
        THROW 50001, N'Warehouse not found.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.SupplierReplicas WHERE Id = @SupplierId)
        THROW 50001, N'Supplier not found.', 1;

    DECLARE @Seq INT = ISNULL((SELECT MAX(Id) FROM dbo.VendorReturns WITH (UPDLOCK, HOLDLOCK)), 0) + 1;
    DECLARE @Num NVARCHAR(32) = CONCAT(N'RTV-', FORMAT(SYSUTCDATETIME(), 'yyyyMM'), N'-', RIGHT(CONCAT(N'0000', @Seq), 4));

    INSERT INTO dbo.VendorReturns
        (ReturnNumber, SupplierId, WarehouseId, SourceInboundRequestId, SourceIqcId,
         Status, Reason, Notes, CreatedByUserId)
    VALUES
        (@Num, @SupplierId, @WarehouseId, @SourceInboundRequestId, @SourceIqcId,
         N'Draft', @Reason, @Notes, @CreatedByUserId);

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_VendorReturns_InsertLine
    @VendorReturnId INT,
    @LineNumber     INT,
    @MaterialId     INT,
    @LotId          INT           = NULL,
    @PackageId      INT           = NULL,
    @FromBinId      INT           = NULL,
    @ReturnQuantity DECIMAL(18,4),
    @UnitCost       DECIMAL(18,2) = 0,
    @Reason         NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.MaterialReplicas WHERE Id = @MaterialId)
        THROW 50001, N'Material not found.', 1;

    DECLARE @LineAmount DECIMAL(18,2) = ROUND(@ReturnQuantity * @UnitCost, 2);

    INSERT INTO dbo.VendorReturnDetails
        (VendorReturnId, LineNumber, MaterialId, LotId, PackageId, FromBinId,
         ReturnQuantity, UnitCost, LineAmount, Reason)
    VALUES
        (@VendorReturnId, @LineNumber, @MaterialId, @LotId, @PackageId, @FromBinId,
         @ReturnQuantity, @UnitCost, @LineAmount, @Reason);

    UPDATE dbo.VendorReturns
    SET    TotalQuantity = (SELECT ISNULL(SUM(ReturnQuantity), 0) FROM dbo.VendorReturnDetails WHERE VendorReturnId = @VendorReturnId),
           TotalAmount   = (SELECT ISNULL(SUM(LineAmount), 0)     FROM dbo.VendorReturnDetails WHERE VendorReturnId = @VendorReturnId)
    WHERE  Id = @VendorReturnId;

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_VendorReturns_Approve
    @Id               INT,
    @ApprovedByUserId INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.VendorReturns
    SET    Status           = N'Approved',
           ApprovedByUserId = @ApprovedByUserId,
           ApprovedAt       = SYSUTCDATETIME()
    WHERE  Id = @Id AND Status = N'Draft';

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_VendorReturns_Complete
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.VendorReturns
    SET    Status      = N'Completed',
           CompletedAt = SYSUTCDATETIME()
    WHERE  Id = @Id AND Status = N'Dispatched';

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_VendorReturns_Cancel
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.VendorReturns
    SET    Status = N'Cancelled'
    WHERE  Id = @Id AND Status IN (N'Draft', N'Approved');

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Stocktakes_Search
    @WarehouseId INT          = NULL,
    @Status      NVARCHAR(24) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.Id,
           s.SessionNumber,
           s.WarehouseId,
           w.Code AS WarehouseCode,
           w.Name AS WarehouseName,
           s.ZoneCode,
           s.CountType,
           s.Status,
           s.FreezeInventory,
           s.SnapshotAt,
           s.Notes,
           cu.FullName AS CreatedByFullName,
           au.FullName AS ApprovedByFullName,
           s.ApprovedAt,
           s.CreatedAt,
           (SELECT COUNT(1) FROM dbo.StocktakeLines l WHERE l.SessionId = s.Id) AS TotalLines,
           (SELECT COUNT(1) FROM dbo.StocktakeLines l WHERE l.SessionId = s.Id AND l.CountedQty IS NOT NULL) AS CountedLines,
           (SELECT COUNT(1) FROM dbo.StocktakeLines l WHERE l.SessionId = s.Id AND l.VarianceQty IS NOT NULL AND l.VarianceQty <> 0) AS VarianceLines
    FROM   dbo.StocktakeSessions s
    JOIN   dbo.WarehouseReplicas w ON w.Id = s.WarehouseId
    JOIN   dbo.UserReplicas cu     ON cu.Id = s.CreatedByUserId
    LEFT JOIN dbo.UserReplicas au  ON au.Id = s.ApprovedByUserId
    WHERE  (@WarehouseId IS NULL OR s.WarehouseId = @WarehouseId)
      AND  (@Status      IS NULL OR s.Status = @Status)
    ORDER BY s.CreatedAt DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Stocktakes_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.Id,
           s.SessionNumber,
           s.WarehouseId,
           w.Code AS WarehouseCode,
           w.Name AS WarehouseName,
           s.ZoneCode,
           s.CountType,
           s.Status,
           s.FreezeInventory,
           s.SnapshotAt,
           s.Notes,
           cu.FullName AS CreatedByFullName,
           au.FullName AS ApprovedByFullName,
           s.ApprovedAt,
           s.CreatedAt,
           (SELECT COUNT(1) FROM dbo.StocktakeLines l WHERE l.SessionId = s.Id) AS TotalLines,
           (SELECT COUNT(1) FROM dbo.StocktakeLines l WHERE l.SessionId = s.Id AND l.CountedQty IS NOT NULL) AS CountedLines,
           (SELECT COUNT(1) FROM dbo.StocktakeLines l WHERE l.SessionId = s.Id AND l.VarianceQty IS NOT NULL AND l.VarianceQty <> 0) AS VarianceLines
    FROM   dbo.StocktakeSessions s
    JOIN   dbo.WarehouseReplicas w ON w.Id = s.WarehouseId
    JOIN   dbo.UserReplicas cu     ON cu.Id = s.CreatedByUserId
    LEFT JOIN dbo.UserReplicas au  ON au.Id = s.ApprovedByUserId
    WHERE  s.Id = @Id;

    SELECT l.Id,
           l.SessionId,
           l.MaterialId,
           m.MaterialCode,
           m.MaterialName,
           u.Code AS UomCode,
           l.LotId,
           lot.LotNumber,
           l.BinId,
           b.Code AS BinCode,
           l.SystemQty,
           l.CountedQty,
           l.VarianceQty,
           l.AdjustmentReason,
           cu.FullName AS CountedByFullName,
           l.CountedAt
    FROM   dbo.StocktakeLines l
    JOIN   dbo.MaterialReplicas m        ON m.Id = l.MaterialId
    JOIN   dbo.UnitReplicas u   ON u.Id = m.UomId
    LEFT JOIN dbo.InventoryLots lot ON lot.Id = l.LotId
    LEFT JOIN dbo.BinReplicas b ON b.Id = l.BinId
    LEFT JOIN dbo.UserReplicas cu        ON cu.Id = l.CountedByUserId
    WHERE  l.SessionId = @Id
    ORDER BY ISNULL(b.Code, N''), m.MaterialCode, lot.LotNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Stocktakes_Create
    @WarehouseId     INT,
    @ZoneCode        NVARCHAR(32)   = NULL,
    @CountType       NVARCHAR(24)   = N'CycleCount',
    @FreezeInventory BIT            = 0,
    @Notes           NVARCHAR(1000) = NULL,
    @CreatedByUserId INT
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.WarehouseReplicas WHERE Id = @WarehouseId)
        THROW 50001, N'Warehouse not found.', 1;

    DECLARE @Seq INT = ISNULL((SELECT MAX(Id) FROM dbo.StocktakeSessions WITH (UPDLOCK, HOLDLOCK)), 0) + 1;
    DECLARE @Num NVARCHAR(32) = CONCAT(N'STK-', FORMAT(SYSUTCDATETIME(), 'yyyyMM'), N'-', RIGHT(CONCAT(N'0000', @Seq), 4));

    INSERT INTO dbo.StocktakeSessions
        (SessionNumber, WarehouseId, ZoneCode, CountType, Status, FreezeInventory, SnapshotAt, Notes, CreatedByUserId)
    VALUES
        (@Num, @WarehouseId, NULLIF(LTRIM(RTRIM(@ZoneCode)), N''), @CountType, N'Counting', @FreezeInventory,
         SYSUTCDATETIME(), @Notes, @CreatedByUserId);

    DECLARE @SessionId INT = CAST(SCOPE_IDENTITY() AS INT);

    -- Chụp snapshot theo từng lô đang có tồn
    INSERT INTO dbo.StocktakeLines (SessionId, MaterialId, LotId, BinId, SystemQty)
    SELECT @SessionId, l.MaterialId, l.Id, l.BinId, l.OnHandQuantity
    FROM   dbo.InventoryLots l
    LEFT JOIN dbo.BinReplicas b ON b.Id = l.BinId
    WHERE  l.WarehouseId = @WarehouseId
      AND  l.OnHandQuantity > 0
      AND  (@ZoneCode IS NULL OR LTRIM(RTRIM(@ZoneCode)) = N'' OR b.ZoneCode = @ZoneCode);

    SELECT @SessionId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Stocktakes_RecordCount
    @LineId           INT,
    @CountedQty       DECIMAL(18,4),
    @AdjustmentReason NVARCHAR(500)    = NULL,
    @ScanId           UNIQUEIDENTIFIER = NULL,
    @CountedByUserId  INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @CountedQty < 0
        THROW 50003, N'Counted quantity cannot be negative.', 1;

    UPDATE l
    SET    l.CountedQty       = @CountedQty,
           l.AdjustmentReason = COALESCE(@AdjustmentReason, l.AdjustmentReason),
           l.CountedByUserId  = @CountedByUserId,
           l.CountedAt        = SYSUTCDATETIME(),
           l.ScanId           = @ScanId
    FROM   dbo.StocktakeLines l
    JOIN   dbo.StocktakeSessions s ON s.Id = l.SessionId
    WHERE  l.Id = @LineId AND s.Status = N'Counting';

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Stocktakes_Submit
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.StocktakeSessions
    SET    Status = N'PendingApproval'
    WHERE  Id = @Id AND Status = N'Counting';

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Stocktakes_Cancel
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.StocktakeSessions
    SET    Status = N'Cancelled'
    WHERE  Id = @Id AND Status IN (N'Draft', N'Counting', N'PendingApproval');

    SELECT @@ROWCOUNT;
END
GO

/* Doi trang thai, giu khoa dong. Tru ton va ghi so do VendorReturnService lam trong cung transaction. */
CREATE OR ALTER PROCEDURE dbo.usp_VendorReturns_Dispatch
    @Id                 INT,
    @DispatchedByUserId INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Status NVARCHAR(24);
    SELECT @Status = Status FROM dbo.VendorReturns WITH (UPDLOCK) WHERE Id = @Id;

    IF @Status IS NULL
        THROW 50001, N'Vendor return not found.', 1;
    IF @Status <> N'Approved'
        THROW 50002, N'Only approved Vendor Returns can be dispatched.', 1;

    UPDATE dbo.VendorReturns
    SET    Status = N'Dispatched', DispatchedByUserId = @DispatchedByUserId, DispatchedAt = SYSUTCDATETIME()
    WHERE  Id = @Id;

    SELECT N'Dispatched' AS Status;
END
GO

/* Duyet kiem ke: chinh lo, so du va so cai cung luc.
   Ap chenh lech (khong ghi de so dem) nen hang xuat nhap giua luc dem va luc duyet van dung.
   Lo khong xuong duoi phan dang giu cho; so cai ghi dung phan thuc su doi. */
CREATE OR ALTER PROCEDURE dbo.usp_Stocktakes_Approve
    @Id               INT,
    @ApprovedByUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @@TRANCOUNT = 0
        THROW 50000, N'usp_Stocktakes_Approve must run inside a transaction.', 1;

    DECLARE @Status NVARCHAR(24), @SessionNumber NVARCHAR(32);
    SELECT @Status = Status, @SessionNumber = SessionNumber
    FROM   dbo.StocktakeSessions WITH (UPDLOCK)
    WHERE  Id = @Id;

    IF @Status IS NULL
        THROW 50001, N'Stocktake session not found.', 1;
    IF @Status <> N'PendingApproval'
        THROW 50002, N'Only sessions in PendingApproval status can be approved.', 1;

    DECLARE @Adj TABLE (LineId INT PRIMARY KEY, LotId INT, MaterialId INT, WarehouseId INT, BinId INT,
                        UnitCost DECIMAL(18,2), Delta DECIMAL(18,4), Reason NVARCHAR(500));

    INSERT INTO @Adj
    SELECT l.Id, lot.Id, lot.MaterialId, lot.WarehouseId, lot.BinId, lot.UnitCost,
           CASE WHEN lot.OnHandQuantity + l.VarianceQty < lot.ReservedQuantity
                THEN lot.ReservedQuantity - lot.OnHandQuantity ELSE l.VarianceQty END,
           l.AdjustmentReason
    FROM   dbo.StocktakeLines l
    JOIN   dbo.InventoryLots lot WITH (UPDLOCK) ON lot.Id = l.LotId
    WHERE  l.SessionId = @Id AND l.VarianceQty <> 0;

    DELETE FROM @Adj WHERE Delta = 0;

    UPDATE lot
    SET    OnHandQuantity = lot.OnHandQuantity + a.Delta,
           Status         = CASE WHEN lot.OnHandQuantity + a.Delta = 0 AND lot.Status = N'Active' THEN N'Depleted'
                                 WHEN lot.OnHandQuantity + a.Delta > 0 AND lot.Status = N'Depleted' THEN N'Active'
                                 ELSE lot.Status END,
           UpdatedAt      = SYSUTCDATETIME()
    FROM   dbo.InventoryLots lot
    JOIN   @Adj a ON a.LotId = lot.Id;

    DECLARE @Before TABLE (MaterialId INT, WarehouseId INT, OnHand DECIMAL(18,4), PRIMARY KEY (MaterialId, WarehouseId));

    UPDATE b
    SET    OnHandQuantity = b.OnHandQuantity + s.Delta,
           LastMovementAt = SYSUTCDATETIME(),
           UpdatedAt      = SYSUTCDATETIME()
    OUTPUT DELETED.MaterialId, DELETED.WarehouseId, DELETED.OnHandQuantity INTO @Before
    FROM   dbo.InventoryBalances b
    JOIN  (SELECT MaterialId, WarehouseId, SUM(Delta) AS Delta FROM @Adj GROUP BY MaterialId, WarehouseId) s
      ON   s.MaterialId = b.MaterialId AND s.WarehouseId = b.WarehouseId;

    INSERT INTO dbo.InventoryLedger
        (TransactionType, MaterialId, WarehouseId, BinId, LotId, QuantityIn, QuantityOut, BalanceAfter, UnitCost,
         ReferenceType, ReferenceId, ReferenceNo, UserId, UserName, Note)
    SELECT N'Adjustment', a.MaterialId, a.WarehouseId, a.BinId, a.LotId,
           CASE WHEN a.Delta > 0 THEN a.Delta ELSE 0 END,
           CASE WHEN a.Delta < 0 THEN -a.Delta ELSE 0 END,
           b.OnHand + SUM(a.Delta) OVER (PARTITION BY a.MaterialId, a.WarehouseId ORDER BY a.LineId ROWS UNBOUNDED PRECEDING),
           a.UnitCost, N'Stocktake', @Id, @SessionNumber, @ApprovedByUserId,
           (SELECT UserName FROM dbo.UserReplicas WHERE Id = @ApprovedByUserId),
           COALESCE(a.Reason, N'Stocktake adjustment')
    FROM   @Adj a
    JOIN   @Before b ON b.MaterialId = a.MaterialId AND b.WarehouseId = a.WarehouseId
    ORDER BY a.LineId;

    UPDATE dbo.StocktakeSessions
    SET    Status = N'Approved', ApprovedByUserId = @ApprovedByUserId, ApprovedAt = SYSUTCDATETIME()
    WHERE  Id = @Id;

    SELECT N'Approved' AS Status;
END
GO
