/* Stored procedure doi chieu SAP, tach tu ban monolith. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_ClosePeriod
    @PeriodId INT,
    @UserId   INT,
    @Note     NVARCHAR(500) = NULL,
    @Now      DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_sap_close;

        UPDATE dbo.FiscalPeriods
        SET    Status         = N'Closed',
               ClosedAt       = @Now,
               ClosedByUserId = @UserId,
               CloseNote      = @Note,
               UpdatedAt      = @Now
        WHERE  Id = @PeriodId AND Status = N'Open';

        SET @AffectedRows = @@ROWCOUNT;

        IF @AffectedRows > 0
        BEGIN
            INSERT INTO dbo.FiscalPeriodHistories (FiscalPeriodId, Action, Reason, PerformedByUserId, PerformedAt)
            VALUES (@PeriodId, N'Closed', @Note, @UserId, @Now);
        END

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_sap_close;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetAdjustedMaterialIds
    @BatchId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT DISTINCT MaterialId
    FROM   dbo.AccountingAdjustments
    WHERE  SAPImportBatchId = @BatchId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetAdjustments
    @BatchId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT a.Id, a.AdjustmentNumber, a.SAPImportBatchId AS SapImportBatchId,
           a.ReconciliationResultId, a.MaterialId, a.DepartmentId,
           a.AdjustmentType, a.Amount, a.Reason, a.BudgetTransactionId,
           a.CreatedByUserId, a.CreatedByUserName, a.CreatedAt,
           m.MaterialCode, m.MaterialName,
           d.Code AS DepartmentCode,
           u.FullName AS CreatedByFullName
    FROM dbo.AccountingAdjustments a
    JOIN dbo.MaterialReplicas m        ON m.Id = a.MaterialId
    LEFT JOIN dbo.DepartmentReplicas d ON d.Id = a.DepartmentId
    LEFT JOIN dbo.UserReplicas u       ON u.Id = a.CreatedByUserId
    WHERE a.SAPImportBatchId = @BatchId
    ORDER BY a.Id DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetBatch
    @BatchId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT b.Id, b.BatchNumber, b.FiscalPeriodId, b.FileName, b.FileFormat, b.FileSizeBytes,
           b.Status, b.TotalRows, b.ValidRows, b.ErrorRows, b.LastRunNumber,
           b.ImportedByUserId, b.ImportedAt, b.Notes, b.RowVersion,
           p.PeriodCode, p.Status AS PeriodStatus,
           u.FullName AS ImportedByFullName
    FROM dbo.SAPImportBatches b
    JOIN dbo.FiscalPeriods p ON p.Id = b.FiscalPeriodId
    JOIN dbo.UserReplicas u         ON u.Id = b.ImportedByUserId
    WHERE b.Id = @BatchId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetDetails
    @BatchId     INT,
    @OnlyInvalid BIT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT d.Id, d.SAPImportBatchId AS SapImportBatchId, d.RowNumber,
           d.MaterialCode, d.MaterialId, d.WarehouseCode, d.WarehouseId,
           d.QuantityIn, d.QuantityOut, d.Amount, d.AveragePrice,
           d.IsValid, d.ErrorMessage, d.RawLine,
           m.MaterialName
    FROM dbo.SAPImportDetails d
    LEFT JOIN dbo.MaterialReplicas m ON m.Id = d.MaterialId
    WHERE d.SAPImportBatchId = @BatchId
      AND (@OnlyInvalid IS NULL OR (@OnlyInvalid = 1 AND d.IsValid = 0) OR (@OnlyInvalid = 0 AND d.IsValid = 1))
    ORDER BY d.RowNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetMaterialIdsByCode
AS
BEGIN
    SET NOCOUNT ON;

    SELECT MaterialCode, Id FROM dbo.MaterialReplicas;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetMmsTotals
    @StartDate DATE,
    @EndDate   DATE
AS
BEGIN
    SET NOCOUNT ON;

    SELECT m.Id                AS MaterialId,
           m.MaterialCode,
           m.MaterialName,
           u.Code              AS UomCode,
           m.BudgetRequired,
           SUM(l.QuantityIn)   AS QuantityIn,
           SUM(l.QuantityOut)  AS QuantityOut,
           SUM((l.QuantityIn + l.QuantityOut) * ISNULL(l.UnitCost, 0)) AS Amount
    FROM dbo.InventoryLedger l
    JOIN dbo.MaterialReplicas m  ON m.Id = l.MaterialId
    LEFT JOIN dbo.UnitReplicas u ON u.Id = m.UomId
    WHERE CAST(l.CreatedAt AS DATE) BETWEEN @StartDate AND @EndDate
      AND l.ReferenceType <> N'Seed'
    GROUP BY m.Id, m.MaterialCode, m.MaterialName, u.Code, m.BudgetRequired
    ORDER BY m.MaterialCode;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetPeriodByCode
    @PeriodCode CHAR(7)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PeriodCode, p.[Year], p.[Month], p.StartDate, p.EndDate, p.Status,
           p.QuantityTolerance, p.AmountTolerancePercent, p.AmountToleranceAbsolute,
           p.ClosedAt, p.ClosedByUserId, p.CloseNote,
           p.ReopenedAt, p.ReopenedByUserId, p.ReopenReason,
           p.CreatedAt, p.UpdatedAt, p.RowVersion,
           u.FullName  AS ClosedByFullName,
           ru.FullName AS ReopenedByFullName
    FROM dbo.FiscalPeriods p
    LEFT JOIN dbo.UserReplicas u  ON u.Id  = p.ClosedByUserId
    LEFT JOIN dbo.UserReplicas ru ON ru.Id = p.ReopenedByUserId
    WHERE p.PeriodCode = @PeriodCode;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetPeriodByDate
    @OnDate DATE
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PeriodCode, p.[Year], p.[Month], p.StartDate, p.EndDate, p.Status,
           p.QuantityTolerance, p.AmountTolerancePercent, p.AmountToleranceAbsolute,
           p.ClosedAt, p.ClosedByUserId, p.CloseNote,
           p.ReopenedAt, p.ReopenedByUserId, p.ReopenReason,
           p.CreatedAt, p.UpdatedAt, p.RowVersion,
           u.FullName  AS ClosedByFullName,
           ru.FullName AS ReopenedByFullName
    FROM dbo.FiscalPeriods p
    LEFT JOIN dbo.UserReplicas u  ON u.Id  = p.ClosedByUserId
    LEFT JOIN dbo.UserReplicas ru ON ru.Id = p.ReopenedByUserId
    WHERE @OnDate BETWEEN p.StartDate AND p.EndDate;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetPeriodById
    @PeriodId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PeriodCode, p.[Year], p.[Month], p.StartDate, p.EndDate, p.Status,
           p.QuantityTolerance, p.AmountTolerancePercent, p.AmountToleranceAbsolute,
           p.ClosedAt, p.ClosedByUserId, p.CloseNote,
           p.ReopenedAt, p.ReopenedByUserId, p.ReopenReason,
           p.CreatedAt, p.UpdatedAt, p.RowVersion,
           u.FullName  AS ClosedByFullName,
           ru.FullName AS ReopenedByFullName
    FROM dbo.FiscalPeriods p
    LEFT JOIN dbo.UserReplicas u  ON u.Id  = p.ClosedByUserId
    LEFT JOIN dbo.UserReplicas ru ON ru.Id = p.ReopenedByUserId
    WHERE p.Id = @PeriodId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetPeriodHistories
    @FiscalPeriodId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT h.Id, h.FiscalPeriodId, p.PeriodCode, h.Action, h.Reason,
           h.PerformedByUserId, u.FullName AS PerformedByFullName, h.PerformedAt
    FROM dbo.FiscalPeriodHistories h
    JOIN dbo.FiscalPeriods p ON p.Id = h.FiscalPeriodId
    JOIN dbo.UserReplicas         u ON u.Id = h.PerformedByUserId
    WHERE (@FiscalPeriodId IS NULL OR h.FiscalPeriodId = @FiscalPeriodId)
    ORDER BY h.PerformedAt DESC, h.Id DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetPeriods
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PeriodCode, p.[Year], p.[Month], p.StartDate, p.EndDate, p.Status,
           p.QuantityTolerance, p.AmountTolerancePercent, p.AmountToleranceAbsolute,
           p.ClosedAt, p.ClosedByUserId, p.CloseNote,
           p.ReopenedAt, p.ReopenedByUserId, p.ReopenReason,
           p.CreatedAt, p.UpdatedAt, p.RowVersion,
           u.FullName  AS ClosedByFullName,
           ru.FullName AS ReopenedByFullName
    FROM dbo.FiscalPeriods p
    LEFT JOIN dbo.UserReplicas u  ON u.Id  = p.ClosedByUserId
    LEFT JOIN dbo.UserReplicas ru ON ru.Id = p.ReopenedByUserId
    ORDER BY p.PeriodCode DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetResults
    @BatchId    INT,
    @RunNumber  INT,
    @ResultType NVARCHAR(24) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TypeFilter NVARCHAR(24) = NULLIF(LTRIM(RTRIM(@ResultType)), N'');

    SELECT r.Id, r.SAPImportBatchId AS SapImportBatchId, r.RunNumber, r.MaterialId,
           r.MmsQuantityIn, r.MmsQuantityOut, r.MmsAmount, r.MmsAveragePrice,
           r.SapQuantityIn, r.SapQuantityOut, r.SapAmount, r.SapAveragePrice,
           r.QuantityDifference, r.AmountDifference, r.PriceDifference,
           r.ResultType, r.WithinTolerance, r.IsResolved, r.CreatedAt,
           m.MaterialCode, m.MaterialName, u.Code AS UomCode
    FROM dbo.ReconciliationResults r
    JOIN dbo.MaterialReplicas m ON m.Id = r.MaterialId
    LEFT JOIN dbo.UnitReplicas u ON u.Id = m.UomId
    WHERE r.SAPImportBatchId = @BatchId
      AND r.RunNumber        = @RunNumber
      AND (@TypeFilter IS NULL OR r.ResultType = @TypeFilter)
    ORDER BY CASE r.ResultType WHEN N'Matched' THEN 1 ELSE 0 END, m.MaterialCode;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_GetWarehouseIdsByCode
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Code, Id FROM dbo.WarehouseReplicas;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_InsertAdjustment
    @AdjustmentNumber       NVARCHAR(32),
    @SapImportBatchId       INT,
    @ReconciliationResultId INT           = NULL,
    @MaterialId             INT,
    @DepartmentId           INT           = NULL,
    @AdjustmentType         NVARCHAR(24),
    @Amount                 DECIMAL(18,2) = NULL,
    @Reason                 NVARCHAR(500),
    @BudgetTransactionId    BIGINT        = NULL,
    @CreatedByUserId        INT,
    @CreatedByUserName      NVARCHAR(64)  = NULL,
    @CreatedAt              DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.AccountingAdjustments
        (AdjustmentNumber, SAPImportBatchId, ReconciliationResultId, MaterialId,
         DepartmentId, AdjustmentType, Amount, Reason, BudgetTransactionId,
         CreatedByUserId, CreatedByUserName, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@AdjustmentNumber, @SapImportBatchId, @ReconciliationResultId, @MaterialId,
         @DepartmentId, @AdjustmentType, @Amount, @Reason, @BudgetTransactionId,
         @CreatedByUserId, @CreatedByUserName, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_InsertBatch
    @BatchNumber      NVARCHAR(32),
    @FiscalPeriodId   INT,
    @FileName         NVARCHAR(260),
    @FileFormat       NVARCHAR(8),
    @FileSizeBytes    INT,
    @Status           NVARCHAR(16),
    @TotalRows        INT,
    @ValidRows        INT,
    @ErrorRows        INT,
    @ImportedByUserId INT,
    @ImportedAt       DATETIME2(3),
    @Notes            NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.SAPImportBatches
        (BatchNumber, FiscalPeriodId, FileName, FileFormat, FileSizeBytes, Status,
         TotalRows, ValidRows, ErrorRows, ImportedByUserId, ImportedAt, Notes)
    OUTPUT INSERTED.Id
    VALUES
        (@BatchNumber, @FiscalPeriodId, @FileName, @FileFormat, @FileSizeBytes, @Status,
         @TotalRows, @ValidRows, @ErrorRows, @ImportedByUserId, @ImportedAt, @Notes);
END
GO

/* Bulk insert bằng TVP trong 1 round-trip thay vì vòng lặp N câu INSERT (Phương án B). */
CREATE OR ALTER PROCEDURE dbo.usp_Sap_InsertDetails
    @BatchId INT,
    @Rows    dbo.SapImportDetailList READONLY
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.SAPImportDetails
        (SAPImportBatchId, RowNumber, MaterialCode, MaterialId, WarehouseCode, WarehouseId,
         QuantityIn, QuantityOut, Amount, AveragePrice, IsValid, ErrorMessage, RawLine)
    SELECT
        @BatchId, RowNumber, MaterialCode, MaterialId, WarehouseCode, WarehouseId,
        QuantityIn, QuantityOut, Amount, AveragePrice, IsValid, ErrorMessage, RawLine
    FROM @Rows;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_InsertPeriod
    @PeriodCode              CHAR(7),
    @Year                    INT,
    @Month                   INT,
    @StartDate               DATE,
    @EndDate                 DATE,
    @Status                  NVARCHAR(16),
    @QuantityTolerance       DECIMAL(18,4),
    @AmountTolerancePercent  DECIMAL(9,4),
    @AmountToleranceAbsolute DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.FiscalPeriods
        (PeriodCode, [Year], [Month], StartDate, EndDate, Status,
         QuantityTolerance, AmountTolerancePercent, AmountToleranceAbsolute)
    OUTPUT INSERTED.Id
    VALUES
        (@PeriodCode, @Year, @Month, @StartDate, @EndDate, @Status,
         @QuantityTolerance, @AmountTolerancePercent, @AmountToleranceAbsolute);
END
GO

/* Bulk insert kết quả đối chiếu bằng TVP trong 1 round-trip (Phương án B). */
CREATE OR ALTER PROCEDURE dbo.usp_Sap_InsertResults
    @Rows dbo.ReconciliationResultList READONLY
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.ReconciliationResults
        (SAPImportBatchId, RunNumber, MaterialId,
         MmsQuantityIn, MmsQuantityOut, MmsAmount, MmsAveragePrice,
         SapQuantityIn, SapQuantityOut, SapAmount, SapAveragePrice,
         QuantityDifference, AmountDifference, PriceDifference,
         ResultType, WithinTolerance, IsResolved, CreatedAt)
    SELECT
        SapImportBatchId, RunNumber, MaterialId,
        MmsQuantityIn, MmsQuantityOut, MmsAmount, MmsAveragePrice,
        SapQuantityIn, SapQuantityOut, SapAmount, SapAveragePrice,
        QuantityDifference, AmountDifference, PriceDifference,
        ResultType, WithinTolerance, IsResolved, CreatedAt
    FROM @Rows;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_MarkResolved
    @BatchId    INT,
    @RunNumber  INT,
    @MaterialId INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.ReconciliationResults
    SET    IsResolved = 1
    WHERE  SAPImportBatchId = @BatchId AND RunNumber = @RunNumber AND MaterialId = @MaterialId;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_ReopenPeriod
    @PeriodId INT,
    @UserId   INT,
    @Reason   NVARCHAR(500),
    @Now      DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_sap_reopen;

        UPDATE dbo.FiscalPeriods
        SET    Status           = N'Open',
               ReopenedAt       = @Now,
               ReopenedByUserId = @UserId,
               ReopenReason     = @Reason,
               UpdatedAt        = @Now
        WHERE  Id = @PeriodId AND Status = N'Closed';

        SET @AffectedRows = @@ROWCOUNT;

        IF @AffectedRows > 0
        BEGIN
            INSERT INTO dbo.FiscalPeriodHistories (FiscalPeriodId, Action, Reason, PerformedByUserId, PerformedAt)
            VALUES (@PeriodId, N'Reopened', @Reason, @UserId, @Now);
        END

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_sap_reopen;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_SearchBatches
    @FiscalPeriodId INT           = NULL,
    @Search         NVARCHAR(200) = NULL,
    @SortBy         NVARCHAR(64)  = NULL,
    @Offset         INT           = 0,
    @PageSize       INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Trimmed NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Like    NVARCHAR(204) = CASE WHEN @Trimmed IS NULL THEN NULL ELSE N'%' + @Trimmed + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'batchnumber', N'importedat', N'status')
        SET @SortKey = N'id';

    SELECT COUNT(1)
    FROM dbo.SAPImportBatches b
    WHERE (@FiscalPeriodId IS NULL OR @FiscalPeriodId <= 0 OR b.FiscalPeriodId = @FiscalPeriodId)
      AND (@Trimmed IS NULL OR b.BatchNumber LIKE @Like OR b.FileName LIKE @Like);

    SELECT b.Id, b.BatchNumber, b.FiscalPeriodId, b.FileName, b.FileFormat, b.FileSizeBytes,
           b.Status, b.TotalRows, b.ValidRows, b.ErrorRows, b.LastRunNumber,
           b.ImportedByUserId, b.ImportedAt, b.Notes, b.RowVersion,
           p.PeriodCode, p.Status AS PeriodStatus,
           u.FullName AS ImportedByFullName
    FROM dbo.SAPImportBatches b
    JOIN dbo.FiscalPeriods p ON p.Id = b.FiscalPeriodId
    JOIN dbo.UserReplicas u         ON u.Id = b.ImportedByUserId
    WHERE (@FiscalPeriodId IS NULL OR @FiscalPeriodId <= 0 OR b.FiscalPeriodId = @FiscalPeriodId)
      AND (@Trimmed IS NULL OR b.BatchNumber LIKE @Like OR b.FileName LIKE @Like)
    ORDER BY
        CASE WHEN @SortKey = N'batchnumber' THEN b.BatchNumber END DESC,
        CASE WHEN @SortKey = N'importedat'  THEN b.ImportedAt  END DESC,
        CASE WHEN @SortKey = N'status'      THEN b.Status      END DESC,
        b.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Sap_SetBatchRun
    @BatchId   INT,
    @RunNumber INT,
    @Status    NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.SAPImportBatches
    SET    LastRunNumber = @RunNumber,
           Status        = @Status
    WHERE  Id = @BatchId;

    SELECT @@ROWCOUNT;
END
GO

