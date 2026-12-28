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

CREATE OR ALTER PROCEDURE dbo.usp_Budget_CreateTopUpRequest
    @YearMonth         CHAR(7),
    @DepartmentId      INT,
    @CostCenterId      INT           = NULL,
    @WbsCodeId         INT           = NULL,
    @RequestedAmount   DECIMAL(18,2),
    @Reason            NVARCHAR(500),
    @ContactName       NVARCHAR(120),
    @ContactEmail      NVARCHAR(160),
    @RequestedByUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.BudgetTopUpRequests
        (YearMonth, DepartmentId, CostCenterId, WbsCodeId, RequestedAmount, Reason, ContactName, ContactEmail, RequestedByUserId, Status)
    VALUES
        (@YearMonth, @DepartmentId, @CostCenterId, @WbsCodeId, @RequestedAmount, @Reason, @ContactName, @ContactEmail, @RequestedByUserId, N'Sent');

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budget_CreateWbsCode
    @Code          NVARCHAR(40),
    @Name          NVARCHAR(200),
    @Category      NVARCHAR(16),
    @CostCenterId  INT,
    @DepartmentId  INT,
    @MonthlyBudget DECIMAL(18,2),
    @ContactName   NVARCHAR(120),
    @ContactEmail  NVARCHAR(160),
    @ContactPhone  NVARCHAR(40) = NULL,
    @ValidFrom     DATE,
    @ValidTo       DATE
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.WbsCodes
        (Code, Name, Category, CostCenterId, DepartmentId, MonthlyBudget, ContactName, ContactEmail, ContactPhone, ValidFrom, ValidTo, IsActive)
    VALUES
        (@Code, @Name, @Category, @CostCenterId, @DepartmentId, @MonthlyBudget, @ContactName, @ContactEmail, @ContactPhone, @ValidFrom, @ValidTo, 1);

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END;
GO

-- =============================================================================
-- SP 3-8: CostCenter / WBS master, Top-up request, IssueRequest cost tracking
-- =============================================================================
CREATE OR ALTER PROCEDURE dbo.usp_Budget_GetCostCenters
    @DepartmentId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        cc.Id, cc.Code, cc.Name, cc.DepartmentId,
        d.Code AS DepartmentCode, d.Name AS DepartmentName,
        cc.IsDefault, cc.ContactName, cc.ContactEmail, cc.ContactPhone, cc.IsActive
    FROM dbo.CostCenters cc
    JOIN dbo.DepartmentReplicas d ON d.Id = cc.DepartmentId
    WHERE cc.IsActive = 1
      AND (@DepartmentId IS NULL OR cc.DepartmentId = @DepartmentId)
    ORDER BY d.Code ASC, cc.IsDefault DESC, cc.Code ASC;
END;
GO

-- =============================================================================
-- SP 1: Monthly Budget Check (theo tháng, phòng ban, Cost Center, WBS + Contact)
-- =============================================================================
CREATE OR ALTER PROCEDURE dbo.usp_Budget_GetMonthlyCheck
    @YearMonth    CHAR(7),
    @DepartmentId INT           = NULL,
    @Search       NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @FromDate DATE = TRY_CONVERT(DATE, @YearMonth + '-01');
    IF @FromDate IS NULL
        SET @FromDate = DATEFROMPARTS(YEAR(GETUTCDATE()), MONTH(GETUTCDATE()), 1);
    DECLARE @ToDate DATE = DATEADD(MONTH, 1, @FromDate);
    DECLARE @Q NVARCHAR(102) = CASE WHEN @Search IS NULL OR LTRIM(RTRIM(@Search)) = N'' THEN NULL ELSE N'%' + LTRIM(RTRIM(@Search)) + N'%' END;

    SELECT
        w.Id                                                      AS WbsCodeId,
        w.Code                                                    AS WbsCode,
        w.Name                                                    AS WbsName,
        w.Category                                                AS Category,
        cc.Id                                                     AS CostCenterId,
        cc.Code                                                   AS CostCenterCode,
        cc.Name                                                   AS CostCenterName,
        d.Id                                                      AS DepartmentId,
        d.Code                                                    AS DepartmentCode,
        d.Name                                                    AS DepartmentName,
        @YearMonth                                                AS YearMonth,
        w.MonthlyBudget                                           AS MonthlyBudget,
        ISNULL(agg.ReservedAmount, CAST(0 AS DECIMAL(18,2)))      AS ReservedAmount,
        ISNULL(agg.UsedAmount,     CAST(0 AS DECIMAL(18,2)))      AS UsedAmount,
        w.MonthlyBudget
            - ISNULL(agg.ReservedAmount, CAST(0 AS DECIMAL(18,2)))
            - ISNULL(agg.UsedAmount,     CAST(0 AS DECIMAL(18,2))) AS RemainingAmount,
        ISNULL(agg.RequestCount, 0)                               AS RequestCount,
        w.ContactName                                             AS ContactName,
        w.ContactEmail                                            AS ContactEmail,
        w.ContactPhone                                            AS ContactPhone,
        ISNULL(tu.TopUpCount, 0)                                  AS TopUpRequestCount
    FROM dbo.WbsCodes w
    JOIN dbo.CostCenters cc ON cc.Id = w.CostCenterId
    JOIN dbo.DepartmentReplicas d  ON d.Id  = w.DepartmentId
    OUTER APPLY (
        SELECT
            SUM(CASE
                WHEN ir.ApprovalStatus IN (N'LeaderApproved', N'GPSApproved', N'CancelRequested')
                 AND ir.FulfillmentStatus <> N'Completed'
                THEN ir.BudgetAmount ELSE 0 END) AS ReservedAmount,
            SUM(CASE
                WHEN ir.FulfillmentStatus = N'Completed'
                THEN ir.IssuedAmount ELSE 0 END) AS UsedAmount,
            COUNT(CASE
                WHEN ir.ApprovalStatus NOT IN (N'Cancelled', N'LeaderRejected', N'GPSRejected')
                THEN 1 END) AS RequestCount
        FROM dbo.IssueRequests ir
        WHERE ir.WbsCodeId = w.Id
          AND ir.RequestDate >= @FromDate
          AND ir.RequestDate <  @ToDate
    ) agg
    OUTER APPLY (
        SELECT COUNT(*) AS TopUpCount
        FROM dbo.BudgetTopUpRequests bt
        WHERE bt.WbsCodeId = w.Id
          AND bt.YearMonth = @YearMonth
    ) tu
    WHERE w.IsActive = 1
      AND (@DepartmentId IS NULL OR w.DepartmentId = @DepartmentId)
      AND (@Q IS NULL
           OR w.Code LIKE @Q
           OR w.Name LIKE @Q
           OR cc.Code LIKE @Q
           OR cc.Name LIKE @Q
           OR d.Code LIKE @Q
           OR d.Name LIKE @Q
           OR w.ContactName LIKE @Q)
    ORDER BY d.Code ASC, cc.Code ASC, w.Code ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budget_GetWbsCodes
    @DepartmentId INT = NULL,
    @CostCenterId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        w.Id, w.Code, w.Name, w.Category,
        w.CostCenterId, cc.Code AS CostCenterCode, cc.Name AS CostCenterName,
        w.DepartmentId, d.Code AS DepartmentCode, d.Name AS DepartmentName,
        w.MonthlyBudget, w.ContactName, w.ContactEmail, w.ContactPhone,
        w.ValidFrom, w.ValidTo, w.IsActive
    FROM dbo.WbsCodes w
    JOIN dbo.CostCenters cc ON cc.Id = w.CostCenterId
    JOIN dbo.DepartmentReplicas d  ON d.Id  = w.DepartmentId
    WHERE w.IsActive = 1
      AND (@DepartmentId IS NULL OR w.DepartmentId = @DepartmentId)
      AND (@CostCenterId IS NULL OR w.CostCenterId = @CostCenterId)
    ORDER BY d.Code ASC, cc.Code ASC, w.Code ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budget_GetWbsUsageTrace
    @YearMonth      CHAR(7)       = NULL,
    @DepartmentId   INT           = NULL,
    @CostCenterCode NVARCHAR(40)  = NULL,
    @WbsCode        NVARCHAR(40)  = NULL,
    @RequestNumber  NVARCHAR(40)  = NULL,
    @Material       NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @FromDate DATE = CASE WHEN @YearMonth IS NOT NULL AND LEN(LTRIM(RTRIM(@YearMonth))) = 7
                                  THEN TRY_CONVERT(DATE, LTRIM(RTRIM(@YearMonth)) + '-01')
                                  ELSE NULL END;
    DECLARE @ToDate   DATE = CASE WHEN @FromDate IS NOT NULL THEN DATEADD(MONTH, 1, @FromDate) ELSE NULL END;

    DECLARE @CcQ  NVARCHAR(42)  = CASE WHEN @CostCenterCode IS NULL OR LTRIM(RTRIM(@CostCenterCode)) = N'' THEN NULL ELSE N'%' + LTRIM(RTRIM(@CostCenterCode)) + N'%' END;
    DECLARE @WbsQ NVARCHAR(42)  = CASE WHEN @WbsCode        IS NULL OR LTRIM(RTRIM(@WbsCode))        = N'' THEN NULL ELSE N'%' + LTRIM(RTRIM(@WbsCode))        + N'%' END;
    DECLARE @ReqQ NVARCHAR(42)  = CASE WHEN @RequestNumber  IS NULL OR LTRIM(RTRIM(@RequestNumber))  = N'' THEN NULL ELSE N'%' + LTRIM(RTRIM(@RequestNumber))  + N'%' END;
    DECLARE @MatQ NVARCHAR(102) = CASE WHEN @Material       IS NULL OR LTRIM(RTRIM(@Material))       = N'' THEN NULL ELSE N'%' + LTRIM(RTRIM(@Material))       + N'%' END;

    SELECT
        ISNULL(w.Code,  N'—')                     AS WbsCode,
        ISNULL(w.Name,  N'')                      AS WbsName,
        ISNULL(cc.Code, N'—')                     AS CostCenterCode,
        ISNULL(cc.Name, N'')                      AS CostCenterName,
        d.Id                                      AS DepartmentId,
        d.Code                                    AS DepartmentCode,
        d.Name                                    AS DepartmentName,
        ir.Id                                     AS IssueRequestId,
        ir.RequestNumber                          AS RequestNumber,
        ir.RequestDate                            AS RequestDate,
        ir.ApprovalStatus                         AS ApprovalStatus,
        ir.FulfillmentStatus                      AS FulfillmentStatus,
        u.FullName                                AS RequesterFullName,
        det.Id                                    AS IssueRequestDetailId,
        m.MaterialCode                            AS MaterialCode,
        m.MaterialName                            AS MaterialName,
        uom.Code                                  AS UomCode,
        det.RequestedQuantity                     AS RequestedQuantity,
        det.IssuedQuantity                        AS IssuedQuantity,
        det.UnitPrice                             AS UnitPrice,
        CASE WHEN det.BudgetRequired = 1 THEN det.TotalAmount ELSE CAST(0 AS DECIMAL(18,2)) END AS BudgetAmount,
        CASE WHEN det.BudgetRequired = 1 THEN CAST(det.IssuedQuantity * det.UnitPrice AS DECIMAL(18,2)) ELSE CAST(0 AS DECIMAL(18,2)) END AS IssuedAmount,
        det.BudgetRequired                        AS BudgetRequired
    FROM dbo.IssueRequestDetails det
    JOIN dbo.IssueRequests ir   ON ir.Id  = det.IssueRequestId
    JOIN dbo.DepartmentReplicas d      ON d.Id   = ir.DepartmentId
    JOIN dbo.MaterialReplicas m        ON m.Id   = det.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    JOIN dbo.UserReplicas u            ON u.Id   = ir.RequesterUserId
    LEFT JOIN dbo.CostCenters cc ON cc.Id = ir.CostCenterId
    LEFT JOIN dbo.WbsCodes w     ON w.Id  = ir.WbsCodeId
    WHERE ir.ApprovalStatus NOT IN (N'Cancelled', N'LeaderRejected', N'GPSRejected')
      AND (@FromDate IS NULL OR (ir.RequestDate >= @FromDate AND ir.RequestDate < @ToDate))
      AND (@DepartmentId IS NULL OR ir.DepartmentId = @DepartmentId)
      AND (@CcQ  IS NULL OR cc.Code LIKE @CcQ OR cc.Name LIKE @CcQ)
      AND (@WbsQ IS NULL OR w.Code  LIKE @WbsQ OR w.Name LIKE @WbsQ)
      AND (@ReqQ IS NULL OR ir.RequestNumber LIKE @ReqQ)
      AND (@MatQ IS NULL OR m.MaterialCode LIKE @MatQ OR m.MaterialName LIKE @MatQ)
    ORDER BY ISNULL(w.Code, N'ZZZ') ASC, ir.RequestDate DESC, ir.Id DESC, det.LineNumber ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_ApplyAmounts
    @DepartmentBudgetId INT,
    @ReservedDelta      DECIMAL(18,2),
    @UsedDelta          DECIMAL(18,2),
    @RefundedDelta      DECIMAL(18,2),
    @AdjustedDelta      DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.DepartmentBudgets
    SET    ReservedAmount = ReservedAmount + @ReservedDelta,
           UsedAmount     = UsedAmount     + @UsedDelta,
           RefundedAmount = RefundedAmount + @RefundedDelta,
           AdjustedAmount = AdjustedAmount + @AdjustedDelta,
           UpdatedAt      = SYSUTCDATETIME()
    WHERE  Id = @DepartmentBudgetId;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_Get
    @DepartmentId INT,
    @PeriodId     INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT db.Id, db.DepartmentId, db.BudgetPeriodId,
           db.BudgetAmount, db.AdjustedAmount, db.ReservedAmount, db.UsedAmount,
           db.RefundedAmount, db.AvailableAmount,
           db.CreatedAt, db.UpdatedAt, db.RowVersion,
           d.Code AS DepartmentCode, d.Name AS DepartmentName,
           p.Code AS BudgetPeriodCode
    FROM dbo.DepartmentBudgets db
    JOIN dbo.DepartmentReplicas   d ON d.Id = db.DepartmentId
    JOIN dbo.BudgetPeriods p ON p.Id = db.BudgetPeriodId
    WHERE db.DepartmentId = @DepartmentId AND db.BudgetPeriodId = @PeriodId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_GetForUpdate
    @DepartmentId INT,
    @PeriodId     INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT db.Id, db.DepartmentId, db.BudgetPeriodId,
           db.BudgetAmount, db.AdjustedAmount, db.ReservedAmount, db.UsedAmount,
           db.RefundedAmount, db.AvailableAmount,
           db.CreatedAt, db.UpdatedAt, db.RowVersion,
           d.Code AS DepartmentCode, d.Name AS DepartmentName,
           p.Code AS BudgetPeriodCode
    FROM dbo.DepartmentBudgets db WITH (UPDLOCK, ROWLOCK)
    JOIN dbo.DepartmentReplicas   d ON d.Id = db.DepartmentId
    JOIN dbo.BudgetPeriods p ON p.Id = db.BudgetPeriodId
    WHERE db.DepartmentId = @DepartmentId AND db.BudgetPeriodId = @PeriodId;
END
GO

/* ================================================================= BUDGETS == */

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_GetOpenPeriod
    @OnDate DATE
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (1) Id, Code, Name, StartDate, EndDate, Status, CreatedAt
    FROM   dbo.BudgetPeriods
    WHERE  Status = N'Open' AND @OnDate BETWEEN StartDate AND EndDate
    ORDER BY StartDate DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_GetPeriodById
    @PeriodId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, StartDate, EndDate, Status, CreatedAt
    FROM   dbo.BudgetPeriods
    WHERE  Id = @PeriodId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_GetPeriods
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, StartDate, EndDate, Status, CreatedAt
    FROM   dbo.BudgetPeriods
    ORDER BY StartDate DESC;
END
GO

/* Khóa danh sách kỳ tới hết transaction: hai người cùng mở kỳ hoặc cùng cấp ngân
   sách thì người sau phải chờ, nên không ai thấy "chưa có" rồi cùng chèn. */
CREATE OR ALTER PROCEDURE dbo.usp_Budgets_GetPeriodsForUpdate
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, StartDate, EndDate, Status, CreatedAt
    FROM   dbo.BudgetPeriods WITH (UPDLOCK, HOLDLOCK)
    ORDER BY StartDate DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_InsertPeriod
    @Code      NVARCHAR(32),
    @Name      NVARCHAR(128),
    @StartDate DATE,
    @EndDate   DATE
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.BudgetPeriods (Code, Name, StartDate, EndDate, Status)
    OUTPUT INSERTED.Id
    VALUES (@Code, @Name, @StartDate, @EndDate, N'Open');
END
GO

/* Không trả dòng nào khi phòng ban không có hoặc đã ngừng dùng. */
CREATE OR ALTER PROCEDURE dbo.usp_Budgets_InsertAllocation
    @DepartmentId INT,
    @PeriodId     INT,
    @BudgetAmount DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.DepartmentBudgets (DepartmentId, BudgetPeriodId, BudgetAmount)
    OUTPUT INSERTED.Id
    SELECT d.Id, @PeriodId, @BudgetAmount
    FROM   dbo.DepartmentReplicas d
    WHERE  d.Id = @DepartmentId AND d.IsActive = 1;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_HasTransaction
    @IssueRequestId  INT,
    @TransactionType NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT COUNT(1)
    FROM dbo.BudgetTransactions
    WHERE IssueRequestId = @IssueRequestId AND TransactionType = @TransactionType;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_InsertTransaction
    @DepartmentBudgetId INT,
    @TransactionType    NVARCHAR(16),
    @Amount             DECIMAL(18,2),
    @IssueRequestId     INT           = NULL,
    @ReferenceNo        NVARCHAR(64)  = NULL,
    @Reason             NVARCHAR(500) = NULL,
    @BalanceAfter       DECIMAL(18,2),
    @CreatedByUserId    INT           = NULL,
    @CreatedByUserName  NVARCHAR(64)  = NULL,
    @CreatedAt          DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.BudgetTransactions
        (DepartmentBudgetId, TransactionType, Amount, IssueRequestId, ReferenceNo,
         Reason, BalanceAfter, CreatedByUserId, CreatedByUserName, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@DepartmentBudgetId, @TransactionType, @Amount, @IssueRequestId, @ReferenceNo,
         @Reason, @BalanceAfter, @CreatedByUserId, @CreatedByUserName, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_Reconcile
    @PeriodId     INT = NULL,
    @DepartmentId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT db.Id AS DepartmentBudgetId,
           d.Code AS DepartmentCode,
           db.ReservedAmount + db.UsedAmount AS BalanceCommitted,
           ISNULL(led.Committed, 0)          AS LedgerCommitted,
           db.RefundedAmount                 AS BalanceRefunded,
           ISNULL(led.Refunded, 0)           AS LedgerRefunded,
           db.AdjustedAmount                 AS BalanceAdjusted,
           ISNULL(led.Adjusted, 0)           AS LedgerAdjusted
    FROM dbo.DepartmentBudgets db
    JOIN dbo.DepartmentReplicas d ON d.Id = db.DepartmentId
    OUTER APPLY
    (
        SELECT SUM(CASE bt.TransactionType
                       WHEN N'Reserve' THEN  bt.Amount
                       /* Consume của một phiếu chỉ chuyển từ giữ chỗ sang đã dùng, tổng không
                          đổi. Riêng số dư đầu kỳ (không gắn phiếu) mới cộng thêm. */
                       WHEN N'Consume' THEN CASE WHEN bt.IssueRequestId IS NULL THEN bt.Amount ELSE 0 END
                       WHEN N'Refund'  THEN -bt.Amount
                       ELSE 0 END) AS Committed,
               SUM(CASE WHEN bt.TransactionType = N'Refund'     THEN bt.Amount ELSE 0 END) AS Refunded,
               SUM(CASE WHEN bt.TransactionType = N'Adjustment' THEN bt.Amount ELSE 0 END) AS Adjusted
        FROM dbo.BudgetTransactions bt
        WHERE bt.DepartmentBudgetId = db.Id
    ) led
    WHERE (@PeriodId     IS NULL OR db.BudgetPeriodId = @PeriodId)
      AND (@DepartmentId IS NULL OR db.DepartmentId   = @DepartmentId);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_Search
    @PeriodId     INT           = NULL,
    @DepartmentId INT           = NULL,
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
    IF @SortKey NOT IN (N'departmentcode', N'departmentname', N'budgetamount', N'availableamount', N'reservedamount', N'usedamount')
        SET @SortKey = N'departmentcode';

    SELECT COUNT(1)
    FROM dbo.DepartmentBudgets db
    JOIN dbo.DepartmentReplicas   d ON d.Id = db.DepartmentId
    JOIN dbo.BudgetPeriods p ON p.Id = db.BudgetPeriodId
    WHERE (@PeriodId     IS NULL OR db.BudgetPeriodId = @PeriodId)
      AND (@DepartmentId IS NULL OR db.DepartmentId   = @DepartmentId)
      AND (@Trimmed      IS NULL OR d.Code LIKE @Like OR d.Name LIKE @Like);

    SELECT db.Id, db.DepartmentId, db.BudgetPeriodId,
           db.BudgetAmount, db.AdjustedAmount, db.ReservedAmount, db.UsedAmount,
           db.RefundedAmount, db.AvailableAmount,
           db.CreatedAt, db.UpdatedAt, db.RowVersion,
           d.Code AS DepartmentCode, d.Name AS DepartmentName,
           p.Code AS BudgetPeriodCode
    FROM dbo.DepartmentBudgets db
    JOIN dbo.DepartmentReplicas   d ON d.Id = db.DepartmentId
    JOIN dbo.BudgetPeriods p ON p.Id = db.BudgetPeriodId
    WHERE (@PeriodId     IS NULL OR db.BudgetPeriodId = @PeriodId)
      AND (@DepartmentId IS NULL OR db.DepartmentId   = @DepartmentId)
      AND (@Trimmed      IS NULL OR d.Code LIKE @Like OR d.Name LIKE @Like)
    ORDER BY
        CASE WHEN @SortKey = N'departmentcode'  AND @SortDesc = 0 THEN d.Code             END ASC,
        CASE WHEN @SortKey = N'departmentcode'  AND @SortDesc = 1 THEN d.Code             END DESC,
        CASE WHEN @SortKey = N'departmentname'  AND @SortDesc = 0 THEN d.Name             END ASC,
        CASE WHEN @SortKey = N'departmentname'  AND @SortDesc = 1 THEN d.Name             END DESC,
        CASE WHEN @SortKey = N'budgetamount'    AND @SortDesc = 0 THEN db.BudgetAmount    END ASC,
        CASE WHEN @SortKey = N'budgetamount'    AND @SortDesc = 1 THEN db.BudgetAmount    END DESC,
        CASE WHEN @SortKey = N'availableamount' AND @SortDesc = 0 THEN db.AvailableAmount END ASC,
        CASE WHEN @SortKey = N'availableamount' AND @SortDesc = 1 THEN db.AvailableAmount END DESC,
        CASE WHEN @SortKey = N'reservedamount'  AND @SortDesc = 0 THEN db.ReservedAmount  END ASC,
        CASE WHEN @SortKey = N'reservedamount'  AND @SortDesc = 1 THEN db.ReservedAmount  END DESC,
        CASE WHEN @SortKey = N'usedamount'      AND @SortDesc = 0 THEN db.UsedAmount      END ASC,
        CASE WHEN @SortKey = N'usedamount'      AND @SortDesc = 1 THEN db.UsedAmount      END DESC,
        d.Code ASC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Budgets_SearchTransactions
    @DepartmentBudgetId INT,
    @TransactionType    NVARCHAR(16) = NULL,
    @Offset             INT          = 0,
    @PageSize           INT          = 20
AS
BEGIN
    SET NOCOUNT ON;

    SELECT COUNT(1)
    FROM dbo.BudgetTransactions bt
    WHERE bt.DepartmentBudgetId = @DepartmentBudgetId
      AND (@TransactionType IS NULL OR bt.TransactionType = @TransactionType);

    SELECT bt.Id, bt.DepartmentBudgetId, bt.TransactionType, bt.Amount, bt.IssueRequestId,
           bt.ReferenceNo, bt.Reason, bt.BalanceAfter,
           bt.CreatedByUserId, bt.CreatedByUserName, bt.CreatedAt,
           ir.RequestNumber
    FROM dbo.BudgetTransactions bt
    LEFT JOIN dbo.IssueRequests ir ON ir.Id = bt.IssueRequestId
    WHERE bt.DepartmentBudgetId = @DepartmentBudgetId
      AND (@TransactionType IS NULL OR bt.TransactionType = @TransactionType)
    ORDER BY bt.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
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

CREATE OR ALTER PROCEDURE dbo.usp_IssueApprovalRules_Delete
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_iar_del;

        DELETE FROM dbo.IssueApprovalRules WHERE Id = @Id;
        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_iar_del;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueApprovalRules_Insert
    @RuleName             NVARCHAR(150),
    @DepartmentId         INT           = NULL,
    @RequesterUserId      INT           = NULL,
    @RequesterJobTitle    NVARCHAR(100) = NULL,
    @LeaderApproverUserId INT,
    @LeaderEmail          NVARCHAR(256) = NULL,
    @LeaderPhone          NVARCHAR(32)  = NULL,
    @BackupLeaderUserId   INT           = NULL,
    @BackupLeaderEmail    NVARCHAR(256) = NULL,
    @BackupLeaderPhone    NVARCHAR(32)  = NULL,
    @GpsApproverUserId    INT           = NULL,
    @GpsEmail             NVARCHAR(256) = NULL,
    @GpsPhone             NVARCHAR(32)  = NULL,
    @CcEmails             NVARCHAR(500) = NULL,
    @Priority             INT           = 100,
    @IsActive             BIT           = 1,
    @Note                 NVARCHAR(500) = NULL,
    @CreatedBy            INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_iar_ins;

        INSERT INTO dbo.IssueApprovalRules
            (RuleName, DepartmentId, RequesterUserId, RequesterJobTitle,
             LeaderApproverUserId, LeaderEmail, LeaderPhone,
             BackupLeaderUserId, BackupLeaderEmail, BackupLeaderPhone,
             GpsApproverUserId, GpsEmail, GpsPhone, CcEmails, Priority, IsActive, Note, CreatedBy)
        VALUES
            (@RuleName, @DepartmentId, @RequesterUserId, @RequesterJobTitle,
             @LeaderApproverUserId, @LeaderEmail, @LeaderPhone,
             @BackupLeaderUserId, @BackupLeaderEmail, @BackupLeaderPhone,
             @GpsApproverUserId, @GpsEmail, @GpsPhone, @CcEmails, @Priority, @IsActive, @Note, @CreatedBy);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_iar_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueApprovalRules_ResolveForUser
    @UserId INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @DeptId   INT;
    DECLARE @JobTitle NVARCHAR(100);
    SELECT @DeptId = DepartmentId, @JobTitle = JobTitle FROM dbo.UserReplicas WHERE Id = @UserId;

    SELECT TOP 1
           r.Id, r.RuleName, r.DepartmentId, d.Code AS DepartmentCode, d.Name AS DepartmentName,
           r.RequesterUserId,
           req.UserName    AS RequesterUserName,
           req.FullName    AS RequesterFullName,
           req.Email       AS RequesterEmail,
           req.PhoneNumber AS RequesterPhone,
           COALESCE(r.RequesterJobTitle, req.JobTitle) AS RequesterJobTitle,
           r.LeaderApproverUserId,
           l.UserName      AS LeaderUserName,
           l.FullName      AS LeaderFullName,
           COALESCE(NULLIF(r.LeaderEmail, N''), l.Email)        AS LeaderEmail,
           COALESCE(NULLIF(r.LeaderPhone, N''), l.PhoneNumber)  AS LeaderPhone,
           r.BackupLeaderUserId,
           b.UserName      AS BackupLeaderUserName,
           b.FullName      AS BackupLeaderFullName,
           COALESCE(NULLIF(r.BackupLeaderEmail, N''), b.Email)       AS BackupLeaderEmail,
           COALESCE(NULLIF(r.BackupLeaderPhone, N''), b.PhoneNumber) AS BackupLeaderPhone,
           r.GpsApproverUserId,
           g.UserName      AS GpsUserName,
           g.FullName      AS GpsFullName,
           COALESCE(NULLIF(r.GpsEmail, N''), g.Email)       AS GpsEmail,
           COALESCE(NULLIF(r.GpsPhone, N''), g.PhoneNumber) AS GpsPhone,
           r.CcEmails, r.Priority, r.IsActive, r.Note, r.CreatedAt, r.UpdatedAt
    FROM dbo.IssueApprovalRules r
    LEFT JOIN dbo.DepartmentReplicas d   ON d.Id   = r.DepartmentId
    LEFT JOIN dbo.UserReplicas       req ON req.Id = r.RequesterUserId
    JOIN      dbo.UserReplicas       l   ON l.Id   = r.LeaderApproverUserId AND l.IsActive = 1
    LEFT JOIN dbo.UserReplicas       b   ON b.Id   = r.BackupLeaderUserId   AND b.IsActive = 1
    LEFT JOIN dbo.UserReplicas       g   ON g.Id   = r.GpsApproverUserId    AND g.IsActive = 1
    WHERE r.IsActive = 1
      AND (
            r.RequesterUserId = @UserId
         OR (r.RequesterUserId IS NULL AND r.DepartmentId = @DeptId AND r.RequesterJobTitle IS NOT NULL AND @JobTitle IS NOT NULL AND LOWER(r.RequesterJobTitle) = LOWER(@JobTitle))
         OR (r.RequesterUserId IS NULL AND r.DepartmentId = @DeptId AND r.RequesterJobTitle IS NULL)
      )
    ORDER BY
        CASE
            WHEN r.RequesterUserId = @UserId THEN 1
            WHEN r.RequesterJobTitle IS NOT NULL THEN 2
            ELSE 3
        END ASC,
        r.Priority ASC,
        r.Id ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueApprovalRules_Search
    @DepartmentId         INT           = NULL,
    @LeaderApproverUserId INT           = NULL,
    @IsActive             BIT           = NULL,
    @RuleName             NVARCHAR(200) = NULL,
    @Scope                NVARCHAR(30)  = NULL,   -- SpecificUser | JobTitle | DepartmentDefault
    @Requester            NVARCHAR(200) = NULL,
    @RequesterEmail       NVARCHAR(200) = NULL,
    @RequesterPhone       NVARCHAR(50)  = NULL,
    @Leader               NVARCHAR(200) = NULL,
    @LeaderEmail          NVARCHAR(200) = NULL,
    @LeaderPhone          NVARCHAR(50)  = NULL,
    @Backup               NVARCHAR(200) = NULL,
    @BackupEmail          NVARCHAR(200) = NULL,
    @BackupPhone          NVARCHAR(50)  = NULL,
    @Gps                  NVARCHAR(200) = NULL,
    @GpsEmail             NVARCHAR(200) = NULL,
    @GpsPhone             NVARCHAR(50)  = NULL,
    @Cc                   NVARCHAR(400) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    /* Mỗi ô lọc thành một mẫu LIKE riêng. NULL nghĩa là cột đó không lọc. */
    DECLARE @RuleNameLike       NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@RuleName)),       N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@RuleName))       + N'%' END;
    DECLARE @RequesterLike      NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Requester)),      N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Requester))      + N'%' END;
    DECLARE @RequesterEmailLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@RequesterEmail)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@RequesterEmail)) + N'%' END;
    DECLARE @RequesterPhoneLike NVARCHAR(54)  = CASE WHEN NULLIF(LTRIM(RTRIM(@RequesterPhone)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@RequesterPhone)) + N'%' END;
    DECLARE @LeaderLike         NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Leader)),         N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Leader))         + N'%' END;
    DECLARE @LeaderEmailLike    NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@LeaderEmail)),    N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@LeaderEmail))    + N'%' END;
    DECLARE @LeaderPhoneLike    NVARCHAR(54)  = CASE WHEN NULLIF(LTRIM(RTRIM(@LeaderPhone)),    N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@LeaderPhone))    + N'%' END;
    DECLARE @BackupLike         NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Backup)),         N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Backup))         + N'%' END;
    DECLARE @BackupEmailLike    NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@BackupEmail)),    N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@BackupEmail))    + N'%' END;
    DECLARE @BackupPhoneLike    NVARCHAR(54)  = CASE WHEN NULLIF(LTRIM(RTRIM(@BackupPhone)),    N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@BackupPhone))    + N'%' END;
    DECLARE @GpsLike            NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Gps)),            N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Gps))            + N'%' END;
    DECLARE @GpsEmailLike       NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@GpsEmail)),       N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@GpsEmail))       + N'%' END;
    DECLARE @GpsPhoneLike       NVARCHAR(54)  = CASE WHEN NULLIF(LTRIM(RTRIM(@GpsPhone)),       N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@GpsPhone))       + N'%' END;
    DECLARE @CcLike             NVARCHAR(404) = CASE WHEN NULLIF(LTRIM(RTRIM(@Cc)),             N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Cc))             + N'%' END;
    DECLARE @ScopeKey           NVARCHAR(30)  = NULLIF(LTRIM(RTRIM(@Scope)), N'');

    SELECT r.Id, r.RuleName, r.DepartmentId, d.Code AS DepartmentCode, d.Name AS DepartmentName,
           r.RequesterUserId,
           req.UserName    AS RequesterUserName,
           req.FullName    AS RequesterFullName,
           req.Email       AS RequesterEmail,
           req.PhoneNumber AS RequesterPhone,
           COALESCE(r.RequesterJobTitle, req.JobTitle) AS RequesterJobTitle,
           r.LeaderApproverUserId,
           l.UserName      AS LeaderUserName,
           l.FullName      AS LeaderFullName,
           COALESCE(NULLIF(r.LeaderEmail, N''), l.Email)        AS LeaderEmail,
           COALESCE(NULLIF(r.LeaderPhone, N''), l.PhoneNumber)  AS LeaderPhone,
           r.BackupLeaderUserId,
           b.UserName      AS BackupLeaderUserName,
           b.FullName      AS BackupLeaderFullName,
           COALESCE(NULLIF(r.BackupLeaderEmail, N''), b.Email)       AS BackupLeaderEmail,
           COALESCE(NULLIF(r.BackupLeaderPhone, N''), b.PhoneNumber) AS BackupLeaderPhone,
           r.GpsApproverUserId,
           g.UserName      AS GpsUserName,
           g.FullName      AS GpsFullName,
           COALESCE(NULLIF(r.GpsEmail, N''), g.Email)       AS GpsEmail,
           COALESCE(NULLIF(r.GpsPhone, N''), g.PhoneNumber) AS GpsPhone,
           r.CcEmails, r.Priority, r.IsActive, r.Note, r.CreatedAt, r.UpdatedAt
    FROM dbo.IssueApprovalRules r
    LEFT JOIN dbo.DepartmentReplicas d   ON d.Id   = r.DepartmentId
    LEFT JOIN dbo.UserReplicas       req ON req.Id = r.RequesterUserId
    JOIN      dbo.UserReplicas       l   ON l.Id   = r.LeaderApproverUserId
    LEFT JOIN dbo.UserReplicas       b   ON b.Id   = r.BackupLeaderUserId
    LEFT JOIN dbo.UserReplicas       g   ON g.Id   = r.GpsApproverUserId
    WHERE (@DepartmentId         IS NULL OR r.DepartmentId = @DepartmentId)
      AND (@LeaderApproverUserId IS NULL OR r.LeaderApproverUserId = @LeaderApproverUserId OR r.BackupLeaderUserId = @LeaderApproverUserId)
      AND (@IsActive             IS NULL OR r.IsActive = @IsActive)
      AND (@RuleNameLike         IS NULL OR r.RuleName LIKE @RuleNameLike OR r.Note LIKE @RuleNameLike)
      /* Phạm vi khớp đúng cách màn hình gắn nhãn cho dòng. */
      AND (@ScopeKey IS NULL
           OR (@ScopeKey = N'SpecificUser'      AND r.RequesterUserId IS NOT NULL)
           OR (@ScopeKey = N'JobTitle'          AND r.RequesterUserId IS NULL AND r.RequesterJobTitle IS NOT NULL)
           OR (@ScopeKey = N'DepartmentDefault' AND r.RequesterUserId IS NULL AND r.RequesterJobTitle IS NULL))
      /* Cột người yêu cầu hiện tên, tài khoản và chức vụ; dòng theo phòng thì
         hiện tên phòng — lọc đúng những gì mắt đọc được trên ô đó. */
      AND (@RequesterLike IS NULL
           OR req.FullName LIKE @RequesterLike OR req.UserName LIKE @RequesterLike
           OR COALESCE(r.RequesterJobTitle, req.JobTitle) LIKE @RequesterLike
           OR (r.RequesterUserId IS NULL AND d.Name LIKE @RequesterLike))
      AND (@RequesterEmailLike IS NULL OR req.Email       LIKE @RequesterEmailLike)
      AND (@RequesterPhoneLike IS NULL OR req.PhoneNumber LIKE @RequesterPhoneLike)
      AND (@LeaderLike      IS NULL OR l.FullName LIKE @LeaderLike OR l.UserName LIKE @LeaderLike)
      AND (@LeaderEmailLike IS NULL OR COALESCE(NULLIF(r.LeaderEmail, N''), l.Email)       LIKE @LeaderEmailLike)
      AND (@LeaderPhoneLike IS NULL OR COALESCE(NULLIF(r.LeaderPhone, N''), l.PhoneNumber) LIKE @LeaderPhoneLike)
      AND (@BackupLike      IS NULL OR b.FullName LIKE @BackupLike OR b.UserName LIKE @BackupLike)
      AND (@BackupEmailLike IS NULL OR COALESCE(NULLIF(r.BackupLeaderEmail, N''), b.Email)       LIKE @BackupEmailLike)
      AND (@BackupPhoneLike IS NULL OR COALESCE(NULLIF(r.BackupLeaderPhone, N''), b.PhoneNumber) LIKE @BackupPhoneLike)
      AND (@GpsLike      IS NULL OR g.FullName LIKE @GpsLike OR g.UserName LIKE @GpsLike)
      AND (@GpsEmailLike IS NULL OR COALESCE(NULLIF(r.GpsEmail, N''), g.Email)       LIKE @GpsEmailLike)
      AND (@GpsPhoneLike IS NULL OR COALESCE(NULLIF(r.GpsPhone, N''), g.PhoneNumber) LIKE @GpsPhoneLike)
      AND (@CcLike       IS NULL OR r.CcEmails LIKE @CcLike)
    ORDER BY r.Priority ASC, r.Id ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueApprovalRules_Update
    @Id                   INT,
    @RuleName             NVARCHAR(150),
    @DepartmentId         INT           = NULL,
    @RequesterUserId      INT           = NULL,
    @RequesterJobTitle    NVARCHAR(100) = NULL,
    @LeaderApproverUserId INT,
    @LeaderEmail          NVARCHAR(256) = NULL,
    @LeaderPhone          NVARCHAR(32)  = NULL,
    @BackupLeaderUserId   INT           = NULL,
    @BackupLeaderEmail    NVARCHAR(256) = NULL,
    @BackupLeaderPhone    NVARCHAR(32)  = NULL,
    @GpsApproverUserId    INT           = NULL,
    @GpsEmail             NVARCHAR(256) = NULL,
    @GpsPhone             NVARCHAR(32)  = NULL,
    @CcEmails             NVARCHAR(500) = NULL,
    @Priority             INT           = 100,
    @IsActive             BIT           = 1,
    @Note                 NVARCHAR(500) = NULL,
    @UpdatedBy            INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_iar_upd;

        UPDATE dbo.IssueApprovalRules
        SET    RuleName             = @RuleName,
               DepartmentId         = @DepartmentId,
               RequesterUserId      = @RequesterUserId,
               RequesterJobTitle    = @RequesterJobTitle,
               LeaderApproverUserId = @LeaderApproverUserId,
               LeaderEmail          = @LeaderEmail,
               LeaderPhone          = @LeaderPhone,
               BackupLeaderUserId   = @BackupLeaderUserId,
               BackupLeaderEmail    = @BackupLeaderEmail,
               BackupLeaderPhone    = @BackupLeaderPhone,
               GpsApproverUserId    = @GpsApproverUserId,
               GpsEmail             = @GpsEmail,
               GpsPhone             = @GpsPhone,
               CcEmails             = @CcEmails,
               Priority             = @Priority,
               IsActive             = @IsActive,
               Note                 = @Note,
               UpdatedAt            = SYSUTCDATETIME(),
               UpdatedBy            = @UpdatedBy
        WHERE  Id = @Id;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_iar_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_AssignApprovers
    @Id                   INT,
    @AssignedLeaderUserId INT = NULL,
    @AssignedGpsUserId    INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.IssueRequests
    SET    AssignedLeaderUserId = @AssignedLeaderUserId,
           AssignedGpsUserId    = @AssignedGpsUserId
    WHERE  Id = @Id
      AND  ApprovalStatus = N'Draft';

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_ChangeApprovalStatus
    @RequestId              INT,
    @ExpectedApprovalStatus NVARCHAR(24),
    @NewApprovalStatus      NVARCHAR(24),
    @ClosingReason          NVARCHAR(500) = NULL,
    @Now                    DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.IssueRequests
    SET    ApprovalStatus = @NewApprovalStatus,
           ClosingReason  = ISNULL(@ClosingReason, ClosingReason),
           SubmittedAt    = CASE WHEN @NewApprovalStatus = N'Submitted'
                                 THEN @Now ELSE SubmittedAt END,
           UpdatedAt      = @Now
    WHERE  Id = @RequestId AND ApprovalStatus = @ExpectedApprovalStatus;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_ChangeFulfillmentStatus
    @RequestId                 INT,
    @ExpectedFulfillmentStatus NVARCHAR(24),
    @NewFulfillmentStatus      NVARCHAR(24),
    @IssuedAmount              DECIMAL(18,2) = NULL,
    @CompletedAt               DATETIME2(3)  = NULL,
    @ClosingReason             NVARCHAR(500) = NULL,
    @Now                       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.IssueRequests
    SET    FulfillmentStatus = @NewFulfillmentStatus,
           IssuedAmount      = ISNULL(@IssuedAmount, IssuedAmount),
           CompletedAt       = ISNULL(@CompletedAt, CompletedAt),
           ClosingReason     = ISNULL(@ClosingReason, ClosingReason),
           UpdatedAt         = @Now
    WHERE  Id = @RequestId AND FulfillmentStatus = @ExpectedFulfillmentStatus;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_DeleteDetails
    @RequestId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_ird_del;

        DELETE FROM dbo.IssueRequestDetails WHERE IssueRequestId = @RequestId;
        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_ird_del;
        THROW;
    END CATCH
END
GO

-- =============================================================================
-- 70_sp_issue_request_delete_draft.sql
-- Hard-delete an IssueRequest that is still in Draft status (no approvals/budget/picking).
-- =============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_DeleteDraft
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.IssueRequests
        WHERE Id = @Id AND ApprovalStatus = N'Draft'
    )
    BEGIN
        SELECT CAST(0 AS INT);
        RETURN;
    END;

    DELETE FROM dbo.IssueRequestDetails WHERE IssueRequestId = @Id;
    DELETE FROM dbo.IssueApprovals      WHERE IssueRequestId = @Id;
    DELETE FROM dbo.IssueRequests       WHERE Id = @Id AND ApprovalStatus = N'Draft';

    SELECT CAST(@@ROWCOUNT AS INT);
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_GetApprovals
    @RequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, IssueRequestId, ApprovalLevel, ApproverUserId, ApproverUserName,
           Decision, Comment, DeviceId, IPAddress, CreatedAt
    FROM   dbo.IssueApprovals
    WHERE  IssueRequestId = @RequestId
    ORDER BY CreatedAt, Id;
END
GO

/* --------- 4. usp_IssueRequests_GetById trả thêm ShortageReasonId của dòng --
   Bản mới nhất nằm ở file 48; chép lại nguyên văn và chỉ thêm 1 cột vào
   result set thứ hai, để PickingService.CompleteAsync biết dòng nào đã có lý
   do mà không phải truy vấn thêm.                                            */

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT ir.Id, ir.RequestNumber, ir.RequesterUserId, ir.DepartmentId, ir.WarehouseId,
           ir.BudgetPeriodId, ir.RequestDate, ir.RequiredDate, ir.Purpose, ir.Notes,
           ir.ApprovalStatus, ir.FulfillmentStatus, ir.TotalAmount, ir.BudgetAmount, ir.IssuedAmount,
           ir.SubmittedAt, ir.CompletedAt, ir.ClosingReason, ir.CancelRejectedBecause, ir.CreatedAt, ir.UpdatedAt, ir.RowVersion,
           ir.AssignedLeaderUserId, ir.AssignedGpsUserId,
           u.UserName  AS RequesterUserName,
           u.FullName  AS RequesterFullName,
           d.Code      AS DepartmentCode,
           d.Name      AS DepartmentName,
           w.Code      AS WarehouseCode,
           w.Name      AS WarehouseName,
           bp.Code     AS BudgetPeriodCode,
           COALESCE(al.UserName, mgr.UserName, la.ApproverUserName) AS LeaderUserName,
           COALESCE(al.FullName, mgr.FullName, laU.FullName)        AS LeaderFullName,
           la.CreatedAt                                             AS LeaderApprovedAt,
           ga.CreatedAt                                             AS GpsApprovedAt,
           ga.Decision                                              AS GpsDecision
    FROM dbo.IssueRequests ir
    JOIN dbo.UserReplicas         u  ON u.Id  = ir.RequesterUserId
    JOIN dbo.DepartmentReplicas   d  ON d.Id  = ir.DepartmentId
    JOIN dbo.WarehouseReplicas    w  ON w.Id  = ir.WarehouseId
    JOIN dbo.BudgetPeriods bp ON bp.Id = ir.BudgetPeriodId
    LEFT JOIN dbo.UserReplicas    al  ON al.Id  = ir.AssignedLeaderUserId
    LEFT JOIN dbo.UserReplicas    mgr ON mgr.Id = d.ManagerUserId
    OUTER APPLY (
        SELECT TOP 1 a.ApproverUserName, a.ApproverUserId, a.CreatedAt
        FROM dbo.IssueApprovals a
        WHERE a.IssueRequestId = ir.Id AND a.ApprovalLevel = N'Leader'
        ORDER BY a.Id DESC
    ) la
    LEFT JOIN dbo.UserReplicas laU ON laU.Id = la.ApproverUserId
    OUTER APPLY (
        SELECT TOP 1 a.CreatedAt, a.Decision
        FROM dbo.IssueApprovals a
        WHERE a.IssueRequestId = ir.Id AND a.ApprovalLevel = N'GPS'
        ORDER BY a.Id DESC
    ) ga
    WHERE ir.Id = @Id;

    SELECT det.Id, det.IssueRequestId, det.LineNumber, det.MaterialId, det.WarehouseId,
           det.RequestedQuantity, det.IssuedQuantity, det.UnitPrice, det.TotalAmount,
           det.RequiredDate, det.BudgetRequired, det.PackingRequired, det.FifoRequired,
           det.MasterMaterialSize, det.Note, det.CreatedAt, det.UpdatedAt, det.RowVersion,
           det.ShortageReasonId,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode, w.Code AS WarehouseCode
    FROM dbo.IssueRequestDetails det
    JOIN dbo.MaterialReplicas      m   ON m.Id   = det.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    JOIN dbo.WarehouseReplicas     w   ON w.Id   = det.WarehouseId
    WHERE det.IssueRequestId = @Id
    ORDER BY det.LineNumber ASC;

    SELECT a.Id, a.IssueRequestId, a.ApprovalLevel, a.ApproverUserId, a.ApproverUserName,
           a.Decision, a.Comment, a.DeviceId, a.IPAddress, a.CreatedAt
    FROM dbo.IssueApprovals a
    WHERE a.IssueRequestId = @Id
    ORDER BY a.Id ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_GetByNumber
    @RequestNumber NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Id INT;
    SELECT @Id = Id FROM dbo.IssueRequests WHERE RequestNumber = @RequestNumber;

    EXEC dbo.usp_IssueRequests_GetById @Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_GetCostTracking
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        ir.CostCenterId,
        cc.Code AS CostCenterCode,
        cc.Name AS CostCenterName,
        ir.WbsCodeId,
        w.Code  AS WbsCode,
        w.Name  AS WbsName
    FROM dbo.IssueRequests ir
    LEFT JOIN dbo.CostCenters cc ON cc.Id = ir.CostCenterId
    LEFT JOIN dbo.WbsCodes w     ON w.Id  = ir.WbsCodeId
    WHERE ir.Id = @Id;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_GetDetails
    @RequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT det.Id, det.IssueRequestId, det.LineNumber, det.MaterialId, det.WarehouseId,
           det.RequestedQuantity, det.IssuedQuantity, det.UnitPrice, det.TotalAmount,
           det.RequiredDate, det.BudgetRequired, det.PackingRequired, det.FifoRequired,
           det.MasterMaterialSize, det.Note, det.CreatedAt, det.UpdatedAt, det.RowVersion,
           m.MaterialCode, m.MaterialName,
           uom.Code AS UomCode,
           w.Code   AS WarehouseCode
    FROM dbo.IssueRequestDetails det
    JOIN dbo.MaterialReplicas       m   ON m.Id   = det.MaterialId
    JOIN dbo.UnitReplicas  uom ON uom.Id = m.UomId
    JOIN dbo.WarehouseReplicas      w   ON w.Id   = det.WarehouseId
    WHERE det.IssueRequestId = @RequestId
    ORDER BY det.LineNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_GetForUpdate
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT ir.Id, ir.RequestNumber, ir.RequesterUserId, ir.DepartmentId, ir.WarehouseId,
           ir.BudgetPeriodId, ir.RequestDate, ir.RequiredDate, ir.Purpose, ir.Notes,
           ir.ApprovalStatus, ir.FulfillmentStatus, ir.TotalAmount, ir.BudgetAmount,
           ir.IssuedAmount, ir.SubmittedAt, ir.CompletedAt, ir.ClosingReason,
           ir.CreatedAt, ir.UpdatedAt, ir.RowVersion,
           ir.AssignedLeaderUserId, ir.AssignedGpsUserId
    FROM dbo.IssueRequests ir WITH (UPDLOCK, ROWLOCK)
    WHERE ir.Id = @Id;
END
GO

/* ======================= 7. ISSUE REQUESTS SUPPORT ASSIGNED LEADER / GPS == */

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_Insert
    @RequestNumber        NVARCHAR(32),
    @RequesterUserId      INT,
    @DepartmentId         INT,
    @WarehouseId          INT,
    @BudgetPeriodId       INT,
    @RequestDate          DATETIME2(3),
    @RequiredDate         DATE           = NULL,
    @Purpose              NVARCHAR(500),
    @Notes                NVARCHAR(1000) = NULL,
    @ApprovalStatus       NVARCHAR(24),
    @FulfillmentStatus    NVARCHAR(24),
    @TotalAmount          DECIMAL(18,2),
    @BudgetAmount         DECIMAL(18,2),
    @CreatedAt            DATETIME2(3),
    @AssignedLeaderUserId INT            = NULL,
    @AssignedGpsUserId    INT            = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_ir_ins;

        INSERT INTO dbo.IssueRequests
            (RequestNumber, RequesterUserId, DepartmentId, WarehouseId, BudgetPeriodId,
             RequestDate, RequiredDate, Purpose, Notes, ApprovalStatus, FulfillmentStatus,
             TotalAmount, BudgetAmount, CreatedAt, AssignedLeaderUserId, AssignedGpsUserId)
        VALUES
            (@RequestNumber, @RequesterUserId, @DepartmentId, @WarehouseId, @BudgetPeriodId,
             @RequestDate, @RequiredDate, @Purpose, @Notes, @ApprovalStatus, @FulfillmentStatus,
             @TotalAmount, @BudgetAmount, @CreatedAt, @AssignedLeaderUserId, @AssignedGpsUserId);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_ir_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_InsertApproval
    @IssueRequestId   INT,
    @ApprovalLevel    NVARCHAR(16),
    @ApproverUserId   INT,
    @ApproverUserName NVARCHAR(64),
    @Decision         NVARCHAR(16),
    @Comment          NVARCHAR(500) = NULL,
    @DeviceId         NVARCHAR(128) = NULL,
    @IPAddress        NVARCHAR(64)  = NULL,
    @CreatedAt        DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.IssueApprovals
        (IssueRequestId, ApprovalLevel, ApproverUserId, ApproverUserName,
         Decision, Comment, DeviceId, IPAddress, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@IssueRequestId, @ApprovalLevel, @ApproverUserId, @ApproverUserName,
         @Decision, @Comment, @DeviceId, @IPAddress, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_InsertDetail
    @IssueRequestId     INT,
    @LineNumber         INT,
    @MaterialId         INT,
    @WarehouseId        INT,
    @RequestedQuantity  DECIMAL(18,4),
    @UnitPrice          DECIMAL(18,2),
    @TotalAmount        DECIMAL(18,2),
    @RequiredDate       DATE          = NULL,
    @BudgetRequired     BIT,
    @PackingRequired    BIT,
    @FifoRequired       BIT,
    @MasterMaterialSize DECIMAL(18,4),
    @Note               NVARCHAR(500) = NULL,
    @CreatedAt          DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_ird_ins;

        INSERT INTO dbo.IssueRequestDetails
            (IssueRequestId, LineNumber, MaterialId, WarehouseId, RequestedQuantity,
             UnitPrice, TotalAmount, RequiredDate, BudgetRequired, PackingRequired,
             FifoRequired, MasterMaterialSize, Note, CreatedAt)
        VALUES
            (@IssueRequestId, @LineNumber, @MaterialId, @WarehouseId, @RequestedQuantity,
             @UnitPrice, @TotalAmount, @RequiredDate, @BudgetRequired, @PackingRequired,
             @FifoRequired, @MasterMaterialSize, @Note, @CreatedAt);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_ird_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_Search
    @DepartmentId            INT           = NULL,
    @WarehouseId             INT           = NULL,
    @RequesterUserId         INT           = NULL,
    @ViewerUserId            INT           = NULL,
    @ApproverLeaderUserId    INT           = NULL,
    @PendingStatus           NVARCHAR(24)  = NULL,
    @ApprovalStatus          NVARCHAR(24)  = NULL,
    @FulfillmentStatus       NVARCHAR(24)  = NULL,
    @AllowedApprovalStatuses NVARCHAR(400) = NULL,
    @FromDate                DATE          = NULL,
    @ToDate                  DATE          = NULL,
    @RequestNumber           NVARCHAR(200) = NULL,   -- cột Request No.
    @Requester               NVARCHAR(200) = NULL,   -- cột Requester
    @Material                NVARCHAR(200) = NULL,   -- cột Materials
    @SortBy                  NVARCHAR(64)  = NULL,
    @SortDesc                BIT           = 0,
    @Offset                  INT           = 0,
    @PageSize                INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    /* Mỗi cột một tham số thay cho một ô tìm kiếm gộp: ô gộp OR qua mọi cột
       (kể cả EXISTS sang bảng chi tiết) nên mỗi lần gõ là quét toàn bộ; các
       tham số này AND với nhau và chỉ chạm đúng cột đang lọc. */
    DECLARE @NumberLike    NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@RequestNumber)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@RequestNumber)) + N'%' END;
    DECLARE @RequesterLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Requester)),     N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Requester))     + N'%' END;
    DECLARE @MaterialLike  NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Material)),      N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Material))      + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'requestnumber', N'requestdate', N'totalamount', N'approvalstatus', N'createdat')
        SET @SortKey = N'createdat';

    SELECT COUNT(1)
    FROM dbo.IssueRequests ir
    JOIN dbo.UserReplicas u ON u.Id = ir.RequesterUserId
    WHERE (@WarehouseId       IS NULL OR ir.WarehouseId       = @WarehouseId)
      AND (@RequesterUserId   IS NULL OR ir.RequesterUserId   = @RequesterUserId)
      AND (@ApprovalStatus    IS NULL OR ir.ApprovalStatus    = @ApprovalStatus)
      AND (@PendingStatus     IS NULL OR ir.ApprovalStatus    = @PendingStatus)
      AND (@FulfillmentStatus IS NULL OR ir.FulfillmentStatus = @FulfillmentStatus)
      AND (@FromDate          IS NULL OR CAST(ir.RequestDate AS DATE) >= @FromDate)
      AND (@ToDate            IS NULL OR CAST(ir.RequestDate AS DATE) <= @ToDate)
      AND (
            (
              (
                (@ApproverLeaderUserId IS NOT NULL AND (
                    ir.AssignedLeaderUserId = @ApproverLeaderUserId
                    OR (ir.AssignedLeaderUserId IS NULL AND (@DepartmentId IS NULL OR ir.DepartmentId = @DepartmentId))
                    OR EXISTS (
                        SELECT 1 FROM dbo.IssueApprovalRules ar
                        WHERE ar.IsActive = 1 AND ar.BackupLeaderUserId = @ApproverLeaderUserId
                          AND (ar.RequesterUserId = ir.RequesterUserId OR (ar.RequesterUserId IS NULL AND ar.DepartmentId = ir.DepartmentId))
                    )
                ))
                OR (@ApproverLeaderUserId IS NULL AND (@DepartmentId IS NULL OR ir.DepartmentId = @DepartmentId))
              )
              AND (@AllowedApprovalStatuses IS NULL
                   OR ir.ApprovalStatus IN (SELECT value FROM STRING_SPLIT(@AllowedApprovalStatuses, N',')))
            )
            OR (@ViewerUserId IS NOT NULL AND ir.RequesterUserId = @ViewerUserId)
          )
      AND (@NumberLike    IS NULL OR ir.RequestNumber LIKE @NumberLike)
      AND (@RequesterLike IS NULL OR u.FullName LIKE @RequesterLike OR u.UserName LIKE @RequesterLike)
      AND (@MaterialLike  IS NULL
           OR EXISTS (
               SELECT 1
               FROM dbo.IssueRequestDetails det
               JOIN dbo.MaterialReplicas m ON m.Id = det.MaterialId
               WHERE det.IssueRequestId = ir.Id
                 AND (m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
           ));

    /* Chon ma cua trang nay truoc, roi moi lay cot rong va bang phu cho dung so dong do.
       Lam mot lan thi moi phieu trong bang deu phai join va sap xep, cham dan theo so phieu. */
    DECLARE @Page TABLE (Ord INT IDENTITY(1,1) PRIMARY KEY, Id INT NOT NULL);

    INSERT INTO @Page (Id)
    SELECT ir.Id
    FROM dbo.IssueRequests ir
    JOIN dbo.UserReplicas u ON u.Id = ir.RequesterUserId
    WHERE (@WarehouseId       IS NULL OR ir.WarehouseId       = @WarehouseId)
      AND (@RequesterUserId   IS NULL OR ir.RequesterUserId   = @RequesterUserId)
      AND (@ApprovalStatus    IS NULL OR ir.ApprovalStatus    = @ApprovalStatus)
      AND (@PendingStatus     IS NULL OR ir.ApprovalStatus    = @PendingStatus)
      AND (@FulfillmentStatus IS NULL OR ir.FulfillmentStatus = @FulfillmentStatus)
      AND (@FromDate          IS NULL OR CAST(ir.RequestDate AS DATE) >= @FromDate)
      AND (@ToDate            IS NULL OR CAST(ir.RequestDate AS DATE) <= @ToDate)
      AND (
            (
              (
                (@ApproverLeaderUserId IS NOT NULL AND (
                    ir.AssignedLeaderUserId = @ApproverLeaderUserId
                    OR (ir.AssignedLeaderUserId IS NULL AND (@DepartmentId IS NULL OR ir.DepartmentId = @DepartmentId))
                    OR EXISTS (
                        SELECT 1 FROM dbo.IssueApprovalRules ar
                        WHERE ar.IsActive = 1 AND ar.BackupLeaderUserId = @ApproverLeaderUserId
                          AND (ar.RequesterUserId = ir.RequesterUserId OR (ar.RequesterUserId IS NULL AND ar.DepartmentId = ir.DepartmentId))
                    )
                ))
                OR (@ApproverLeaderUserId IS NULL AND (@DepartmentId IS NULL OR ir.DepartmentId = @DepartmentId))
              )
              AND (@AllowedApprovalStatuses IS NULL
                   OR ir.ApprovalStatus IN (SELECT value FROM STRING_SPLIT(@AllowedApprovalStatuses, N',')))
            )
            OR (@ViewerUserId IS NOT NULL AND ir.RequesterUserId = @ViewerUserId)
          )
      AND (@NumberLike    IS NULL OR ir.RequestNumber LIKE @NumberLike)
      AND (@RequesterLike IS NULL OR u.FullName LIKE @RequesterLike OR u.UserName LIKE @RequesterLike)
      AND (@MaterialLike  IS NULL
           OR EXISTS (
               SELECT 1
               FROM dbo.IssueRequestDetails det
               JOIN dbo.MaterialReplicas m ON m.Id = det.MaterialId
               WHERE det.IssueRequestId = ir.Id
                 AND (m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
           ))
    ORDER BY
        CASE WHEN @SortKey = N'requestnumber'  AND @SortDesc = 0 THEN ir.RequestNumber  END ASC,
        CASE WHEN @SortKey = N'requestnumber'  AND @SortDesc = 1 THEN ir.RequestNumber  END DESC,
        CASE WHEN @SortKey = N'requestdate'    AND @SortDesc = 0 THEN ir.RequestDate    END ASC,
        CASE WHEN @SortKey = N'requestdate'    AND @SortDesc = 1 THEN ir.RequestDate    END DESC,
        CASE WHEN @SortKey = N'totalamount'    AND @SortDesc = 0 THEN ir.TotalAmount    END ASC,
        CASE WHEN @SortKey = N'totalamount'    AND @SortDesc = 1 THEN ir.TotalAmount    END DESC,
        CASE WHEN @SortKey = N'approvalstatus' AND @SortDesc = 0 THEN ir.ApprovalStatus END ASC,
        CASE WHEN @SortKey = N'approvalstatus' AND @SortDesc = 1 THEN ir.ApprovalStatus END DESC,
        CASE WHEN @SortKey = N'createdat'      AND @SortDesc = 0 THEN ir.CreatedAt      END ASC,
        CASE WHEN @SortKey = N'createdat'      AND @SortDesc = 1 THEN ir.CreatedAt      END DESC,
        ir.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT ir.Id, ir.RequestNumber,
           u.FullName  AS RequesterFullName,
           d.Code      AS DepartmentCode,
           d.Name      AS DepartmentName,
           w.Code      AS WarehouseCode,
           ir.RequestDate, ir.Purpose, ir.ApprovalStatus, ir.FulfillmentStatus,
           ir.TotalAmount, ir.BudgetAmount,
           (SELECT COUNT(1) FROM dbo.IssueRequestDetails det WHERE det.IssueRequestId = ir.Id) AS LineCount,
           COALESCE(al.UserName, mgr.UserName, la.ApproverUserName) AS LeaderUserName,
           COALESCE(al.FullName, mgr.FullName, laU.FullName)        AS LeaderFullName,
           la.CreatedAt                                             AS LeaderApprovedAt,
           ga.CreatedAt                                             AS GpsApprovedAt,
           ga.Decision                                              AS GpsDecision
    FROM @Page p
    JOIN dbo.IssueRequests ir ON ir.Id = p.Id
    JOIN dbo.UserReplicas       u   ON u.Id   = ir.RequesterUserId
    JOIN dbo.DepartmentReplicas d   ON d.Id   = ir.DepartmentId
    JOIN dbo.WarehouseReplicas  w   ON w.Id   = ir.WarehouseId
    LEFT JOIN dbo.UserReplicas  al  ON al.Id  = ir.AssignedLeaderUserId
    LEFT JOIN dbo.UserReplicas  mgr ON mgr.Id = d.ManagerUserId
    OUTER APPLY (
        SELECT TOP 1 a.ApproverUserName, a.ApproverUserId, a.CreatedAt
        FROM dbo.IssueApprovals a
        WHERE a.IssueRequestId = ir.Id AND a.ApprovalLevel = N'Leader'
        ORDER BY a.Id DESC
    ) la
    LEFT JOIN dbo.UserReplicas laU ON laU.Id = la.ApproverUserId
    OUTER APPLY (
        SELECT TOP 1 a.CreatedAt, a.Decision
        FROM dbo.IssueApprovals a
        WHERE a.IssueRequestId = ir.Id AND a.ApprovalLevel = N'GPS'
        ORDER BY a.Id DESC
    ) ga
    ORDER BY p.Ord;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_SetCostTracking
    @Id           INT,
    @CostCenterId INT = NULL,
    @WbsCodeId    INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.IssueRequests
    SET CostCenterId = @CostCenterId,
        WbsCodeId    = @WbsCodeId
    WHERE Id = @Id;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_IssueRequests_UpdateHeader
    @Id           INT,
    @WarehouseId  INT,
    @RequiredDate DATE           = NULL,
    @Purpose      NVARCHAR(500),
    @Notes        NVARCHAR(1000) = NULL,
    @TotalAmount  DECIMAL(18,2),
    @BudgetAmount DECIMAL(18,2),
    @RowVersion   VARBINARY(8)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_ir_upd;

        UPDATE dbo.IssueRequests
        SET    WarehouseId  = @WarehouseId,
               RequiredDate = @RequiredDate,
               Purpose      = @Purpose,
               Notes        = @Notes,
               TotalAmount  = @TotalAmount,
               BudgetAmount = @BudgetAmount,
               UpdatedAt    = SYSUTCDATETIME()
        WHERE  Id = @Id AND RowVersion = @RowVersion;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_ir_upd;
        THROW;
    END CATCH
END
GO

