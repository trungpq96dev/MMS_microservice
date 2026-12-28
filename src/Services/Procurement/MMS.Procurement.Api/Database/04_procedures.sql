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

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_ChangeApprovalStatus
    @Id             INT,
    @ExpectedStatus NVARCHAR(24),
    @NewStatus      NVARCHAR(24),
    @ClosingReason  NVARCHAR(500) = NULL,
    @Now            DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.InboundRequests
    SET    ApprovalStatus = @NewStatus,
           SubmittedAt    = CASE WHEN @NewStatus = N'Submitted' THEN @Now ELSE SubmittedAt END,
           ClosingReason  = COALESCE(@ClosingReason, ClosingReason),
           UpdatedAt      = @Now
    WHERE  Id = @Id AND ApprovalStatus = @ExpectedStatus;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_DeleteDetails
    @InboundRequestId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_inbd_del;

        DELETE FROM dbo.InboundRequestDetails WHERE InboundRequestId = @InboundRequestId;
        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_inbd_del;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT ir.Id, ir.RequestNumber, ir.InboundType, ir.RequesterUserId, ir.DepartmentId,
           ir.WarehouseId, ir.BinId, ir.SupplierId, ir.PurchaseOrderId, ir.ReferencePoNumber,
           ir.RequestDate, ir.ExpectedDate, ir.Purpose, ir.Notes,
           ir.ApprovalStatus, ir.ReceivingStatus, ir.TotalQuantity, ir.TotalAmount,
           ir.SubmittedAt, ir.SentAt, ir.CompletedAt, ir.ReceivedByUserId, ir.ClosingReason, ir.CancelRejectedBecause, ir.CreatedAt,
           u.FullName     AS RequesterFullName,
           d.Code         AS DepartmentCode,
           d.Name         AS DepartmentName,
           w.Code         AS WarehouseCode,
           w.Name         AS WarehouseName,
           b.Code         AS BinCode,
           b.Name         AS BinName,
           s.Code         AS SupplierCode,
           s.Name         AS SupplierName,
           s.ContactName  AS SupplierContactName,
           s.Phone        AS SupplierPhone,
           s.Email        AS SupplierEmail,
           su.FullName    AS SentByFullName,
           ru.FullName    AS ReceivedByFullName,
           ISNULL((SELECT SUM(det.ReceivedQuantity) FROM dbo.InboundRequestDetails det WHERE det.InboundRequestId = ir.Id), 0) AS TotalReceivedQuantity
    FROM dbo.InboundRequests ir
    JOIN dbo.UserReplicas          u  ON u.Id  = ir.RequesterUserId
    JOIN dbo.DepartmentReplicas    d  ON d.Id  = ir.DepartmentId
    JOIN dbo.WarehouseReplicas     w  ON w.Id  = ir.WarehouseId
    LEFT JOIN dbo.BinReplicas b  ON b.Id  = ir.BinId
    LEFT JOIN dbo.SupplierReplicas     s  ON s.Id  = ir.SupplierId
    LEFT JOIN dbo.UserReplicas         su ON su.Id = ir.SentByUserId
    LEFT JOIN dbo.UserReplicas         ru ON ru.Id = ir.ReceivedByUserId
    WHERE ir.Id = @Id;

    SELECT det.Id, det.InboundRequestId, det.LineNumber, det.MaterialId,
           det.RequestedQuantity, det.ReceivedQuantity, det.RejectedQuantity, det.DamagedQuantity,
           det.UnitCost, det.LineAmount,
           det.ShortageReasonId,
           sr.Code   AS ShortageReasonCode,
           sr.NameEn AS ShortageReasonName,
           sr.NameVi AS ShortageReasonNameVi,
           det.PackingRequired, det.MasterMaterialSize, det.LotId, det.Note,
           COALESCE(det.WarehouseId, ir.WarehouseId)            AS WarehouseId,
           lw.Code                                              AS WarehouseCode,
           lw.Name                                              AS WarehouseName,
           COALESCE(det.BinId, m.DefaultBinId, ir.BinId)        AS BinId,
           lb.Code                                              AS BinCode,
           lb.Name                                              AS BinName,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode,
           c.Name                                               AS CategoryName,
           m.ExpiryDate                                         AS MaterialExpiryDate,
           det.LotNumber
    FROM dbo.InboundRequestDetails det
    JOIN dbo.InboundRequests ir  ON ir.Id  = det.InboundRequestId
    JOIN dbo.MaterialReplicas       m   ON m.Id   = det.MaterialId
    JOIN dbo.UnitReplicas  uom ON uom.Id = m.UomId
    LEFT JOIN dbo.CategoryReplicas c  ON c.Id  = m.CategoryId
    LEFT JOIN dbo.WarehouseReplicas         lw ON lw.Id = COALESCE(det.WarehouseId, ir.WarehouseId)
    LEFT JOIN dbo.BinReplicas      lb ON lb.Id = COALESCE(det.BinId, m.DefaultBinId, ir.BinId)
    LEFT JOIN dbo.ShortageReasonReplicas    sr ON sr.Id = det.ShortageReasonId
    WHERE det.InboundRequestId = @Id
    ORDER BY det.LineNumber;

    SELECT a.Id, a.ApprovalLevel, a.ApproverUserName, a.Decision, a.Comment, a.CreatedAt
    FROM dbo.InboundApprovals a
    WHERE a.InboundRequestId = @Id
    ORDER BY a.Id ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_Insert
    @RequestNumber     NVARCHAR(32),
    @InboundType       NVARCHAR(24),
    @RequesterUserId   INT,
    @DepartmentId      INT,
    @WarehouseId       INT,
    @BinId             INT            = NULL,
    @SupplierId        INT            = NULL,
    @PurchaseOrderId   INT            = NULL,
    @ReferencePoNumber NVARCHAR(32)   = NULL,
    @ExpectedDate      DATE           = NULL,
    @Purpose           NVARCHAR(500),
    @Notes             NVARCHAR(1000) = NULL,
    @TotalQuantity     DECIMAL(18,4),
    @TotalAmount       DECIMAL(18,2),
    @Now               DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_inb_ins;

        INSERT INTO dbo.InboundRequests
            (RequestNumber, InboundType, RequesterUserId, DepartmentId, WarehouseId, BinId,
             SupplierId, PurchaseOrderId, ReferencePoNumber, RequestDate, ExpectedDate, Purpose, Notes,
             ApprovalStatus, ReceivingStatus, TotalQuantity, TotalAmount, CreatedAt)
        VALUES
            (@RequestNumber, @InboundType, @RequesterUserId, @DepartmentId, @WarehouseId, @BinId,
             @SupplierId, @PurchaseOrderId, @ReferencePoNumber, @Now, @ExpectedDate, @Purpose, @Notes,
             N'Draft', N'NotStarted', @TotalQuantity, @TotalAmount, @Now);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_inb_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_InsertDetail
    @InboundRequestId   INT,
    @LineNumber         INT,
    @MaterialId         INT,
    @WarehouseId        INT           = NULL,
    @BinId              INT           = NULL,
    @RequestedQuantity  DECIMAL(18,4),
    @UnitCost           DECIMAL(18,2),
    @LineAmount         DECIMAL(18,2),
    @PackingRequired    BIT,
    @MasterMaterialSize DECIMAL(18,4),
    @Note               NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_inb_det_ins;

        INSERT INTO dbo.InboundRequestDetails
            (InboundRequestId, LineNumber, MaterialId, WarehouseId, BinId, RequestedQuantity, UnitCost,
             LineAmount, PackingRequired, MasterMaterialSize, Note)
        VALUES
            (@InboundRequestId, @LineNumber, @MaterialId, @WarehouseId, @BinId, @RequestedQuantity, @UnitCost,
             @LineAmount, @PackingRequired, @MasterMaterialSize, @Note);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_inb_det_ins;
        THROW;
    END CATCH
END
GO

/* ------------------------------------------- Submitted -> Sent (Gửi NCC) -- */
CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_MarkSent
    @Id           INT,
    @SentByUserId INT,
    @Now          DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_inb_send;

        UPDATE dbo.InboundRequests
        SET    ApprovalStatus = N'Sent',
               SentAt         = @Now,
               SentByUserId   = @SentByUserId,
               UpdatedAt      = @Now
        WHERE  Id = @Id AND ApprovalStatus = N'Submitted';

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_inb_send;
        THROW;
    END CATCH
END
GO

-- =============================================================================
-- 71_sp_inbound_search_material.sql
-- Add @Material filter (Part code / name) to dbo.usp_InboundRequests_Search.
-- =============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_Search
    @ApprovalStatus          NVARCHAR(24)  = NULL,
    @ReceivingStatus         NVARCHAR(24)  = NULL,
    @InboundType             NVARCHAR(24)  = NULL,
    @DepartmentId            INT           = NULL,
    @WarehouseId             INT           = NULL,
    @SupplierId              INT           = NULL,
    @FromDate                DATE          = NULL,
    @ToDate                  DATE          = NULL,
    @RequesterUserId         INT           = NULL,
    @ViewerUserId            INT           = NULL,
    @AllowedApprovalStatuses NVARCHAR(400) = NULL,
    @RequestNumber           NVARCHAR(200) = NULL,
    @PoNumber                NVARCHAR(200) = NULL,
    @CreatedBy               NVARCHAR(200) = NULL,
    @Material                NVARCHAR(200) = NULL,
    @Offset                  INT           = 0,
    @PageSize                INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NumberLike    NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@RequestNumber)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@RequestNumber)) + N'%' END;
    DECLARE @PoLike        NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@PoNumber)),      N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@PoNumber))      + N'%' END;
    DECLARE @CreatedByLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@CreatedBy)),     N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@CreatedBy))     + N'%' END;
    DECLARE @MaterialLike  NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Material)),      N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Material))      + N'%' END;

    SELECT COUNT(1)
    FROM dbo.InboundRequests ir
    JOIN dbo.UserReplicas          u ON u.Id = ir.RequesterUserId
    LEFT JOIN dbo.SupplierReplicas s ON s.Id = ir.SupplierId
    WHERE (@ApprovalStatus  IS NULL OR ir.ApprovalStatus  = @ApprovalStatus)
      AND (@ReceivingStatus IS NULL OR ir.ReceivingStatus = @ReceivingStatus)
      AND (@InboundType     IS NULL OR ir.InboundType     = @InboundType)
      AND (@WarehouseId     IS NULL OR ir.WarehouseId     = @WarehouseId)
      AND (@SupplierId      IS NULL OR ir.SupplierId      = @SupplierId)
      AND (@FromDate        IS NULL OR COALESCE(ir.ExpectedDate, CAST(ir.RequestDate AS DATE)) >= @FromDate)
      AND (@ToDate          IS NULL OR COALESCE(ir.ExpectedDate, CAST(ir.RequestDate AS DATE)) <= @ToDate)
      AND (@RequesterUserId IS NULL OR ir.RequesterUserId = @RequesterUserId)
      AND (
            (
              (@DepartmentId IS NULL OR ir.DepartmentId = @DepartmentId)
              AND (@AllowedApprovalStatuses IS NULL
                   OR ir.ApprovalStatus IN (SELECT value FROM STRING_SPLIT(@AllowedApprovalStatuses, N',')))
            )
            OR (@ViewerUserId IS NOT NULL AND ir.RequesterUserId = @ViewerUserId)
          )
      AND (@NumberLike    IS NULL OR ir.RequestNumber     LIKE @NumberLike)
      AND (@PoLike        IS NULL OR ir.ReferencePoNumber LIKE @PoLike)
      AND (@CreatedByLike IS NULL OR u.FullName           LIKE @CreatedByLike)
      AND (@MaterialLike  IS NULL OR EXISTS (
            SELECT 1
            FROM dbo.InboundRequestDetails det
            JOIN dbo.MaterialReplicas m ON m.Id = det.MaterialId
            WHERE det.InboundRequestId = ir.Id
              AND (m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
          ));

    SELECT ir.Id, ir.RequestNumber, ir.InboundType, ir.RequesterUserId, ir.DepartmentId,
           ir.WarehouseId, ir.BinId, ir.SupplierId, ir.PurchaseOrderId, ir.ReferencePoNumber,
           ir.RequestDate, ir.ExpectedDate, ir.Purpose, ir.ApprovalStatus, ir.ReceivingStatus,
           ir.TotalQuantity, ir.TotalAmount, ir.CompletedAt, ir.CreatedAt,
           u.FullName AS RequesterFullName,
           d.Code     AS DepartmentCode,
           d.Name     AS DepartmentName,
           w.Code     AS WarehouseCode,
           w.Name     AS WarehouseName,
           s.Code     AS SupplierCode,
           s.Name     AS SupplierName,
           (SELECT COUNT(1) FROM dbo.InboundRequestDetails det WHERE det.InboundRequestId = ir.Id) AS LineCount,
           ISNULL((SELECT SUM(det.ReceivedQuantity) FROM dbo.InboundRequestDetails det WHERE det.InboundRequestId = ir.Id), 0) AS TotalReceivedQuantity
    FROM dbo.InboundRequests ir
    JOIN dbo.UserReplicas          u ON u.Id = ir.RequesterUserId
    JOIN dbo.DepartmentReplicas    d ON d.Id = ir.DepartmentId
    JOIN dbo.WarehouseReplicas     w ON w.Id = ir.WarehouseId
    LEFT JOIN dbo.SupplierReplicas s ON s.Id = ir.SupplierId
    WHERE (@ApprovalStatus  IS NULL OR ir.ApprovalStatus  = @ApprovalStatus)
      AND (@ReceivingStatus IS NULL OR ir.ReceivingStatus = @ReceivingStatus)
      AND (@InboundType     IS NULL OR ir.InboundType     = @InboundType)
      AND (@WarehouseId     IS NULL OR ir.WarehouseId     = @WarehouseId)
      AND (@SupplierId      IS NULL OR ir.SupplierId      = @SupplierId)
      AND (@FromDate        IS NULL OR COALESCE(ir.ExpectedDate, CAST(ir.RequestDate AS DATE)) >= @FromDate)
      AND (@ToDate          IS NULL OR COALESCE(ir.ExpectedDate, CAST(ir.RequestDate AS DATE)) <= @ToDate)
      AND (@RequesterUserId IS NULL OR ir.RequesterUserId = @RequesterUserId)
      AND (
            (
              (@DepartmentId IS NULL OR ir.DepartmentId = @DepartmentId)
              AND (@AllowedApprovalStatuses IS NULL
                   OR ir.ApprovalStatus IN (SELECT value FROM STRING_SPLIT(@AllowedApprovalStatuses, N',')))
            )
            OR (@ViewerUserId IS NOT NULL AND ir.RequesterUserId = @ViewerUserId)
          )
      AND (@NumberLike    IS NULL OR ir.RequestNumber     LIKE @NumberLike)
      AND (@PoLike        IS NULL OR ir.ReferencePoNumber LIKE @PoLike)
      AND (@CreatedByLike IS NULL OR u.FullName           LIKE @CreatedByLike)
      AND (@MaterialLike  IS NULL OR EXISTS (
            SELECT 1
            FROM dbo.InboundRequestDetails det
            JOIN dbo.MaterialReplicas m ON m.Id = det.MaterialId
            WHERE det.InboundRequestId = ir.Id
              AND (m.MaterialCode LIKE @MaterialLike OR m.MaterialName LIKE @MaterialLike)
          ))
    ORDER BY ir.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_Update
    @Id                INT,
    @InboundType       NVARCHAR(24),
    @WarehouseId       INT,
    @BinId             INT            = NULL,
    @SupplierId        INT            = NULL,
    @PurchaseOrderId   INT            = NULL,
    @ReferencePoNumber NVARCHAR(32)   = NULL,
    @ExpectedDate      DATE           = NULL,
    @Purpose           NVARCHAR(500),
    @Notes             NVARCHAR(1000) = NULL,
    @TotalQuantity     DECIMAL(18,4),
    @TotalAmount       DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_inb_upd;

        UPDATE dbo.InboundRequests
        SET    InboundType       = @InboundType,
               WarehouseId       = @WarehouseId,
               BinId             = @BinId,
               SupplierId        = @SupplierId,
               PurchaseOrderId   = @PurchaseOrderId,
               ReferencePoNumber = @ReferencePoNumber,
               ExpectedDate      = @ExpectedDate,
               Purpose           = @Purpose,
               Notes             = @Notes,
               TotalQuantity     = @TotalQuantity,
               TotalAmount       = @TotalAmount,
               UpdatedAt         = SYSUTCDATETIME()
        WHERE  Id = @Id AND ApprovalStatus = N'Draft';

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_inb_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_AddOrderLink
    @PlanItemId            INT,
    @PurchaseOrderDetailId INT,
    @Quantity              DECIMAL(18,4)
AS
BEGIN
    SET NOCOUNT ON;

    /* Trần nằm trong chính câu UPDATE: đã đặt + phần mới không vượt kế hoạch.
       Hai request song song không thể cùng thỏa, nên chỉ một cái cộng được. */
    UPDATE dbo.MonthlyPurchasePlanItems
    SET    OrderedQuantity = OrderedQuantity + @Quantity
    WHERE  Id = @PlanItemId
      AND  OrderedQuantity + @Quantity <= PlannedQuantity;

    IF @@ROWCOUNT = 0
    BEGIN
        SELECT 0;
        RETURN;
    END

    INSERT INTO dbo.PurchaseOrderPlanLinks (PlanItemId, PurchaseOrderDetailId, Quantity)
    VALUES (@PlanItemId, @PurchaseOrderDetailId, @Quantity);

    SELECT 1;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_ChangeStatus
    @Id          INT,
    @FromStatus  NVARCHAR(24),
    @ToStatus    NVARCHAR(24),
    @ActorUserId INT          = NULL,
    @Now         DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.MonthlyPurchasePlans
    SET    Status           = @ToStatus,
           ApprovedByUserId = CASE WHEN @ToStatus = N'Approved' THEN @ActorUserId ELSE ApprovedByUserId END,
           ApprovedAt       = CASE WHEN @ToStatus = N'Approved' THEN @Now ELSE ApprovedAt END,
           UpdatedAt        = @Now
    WHERE  Id = @Id AND Status = @FromStatus;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_DeleteItems
    @PlanId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pom_del;

        DELETE FROM dbo.MonthlyPurchasePlanItems WHERE PlanId = @PlanId;
        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pom_del;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PlanCode, p.PlanYear, p.PlanMonth, p.WarehouseId,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           p.Status, p.TotalPlannedAmount, p.Notes,
           p.CreatedByUserId, u.FullName AS CreatedByFullName,
           p.ApprovedByUserId, ap.FullName AS ApprovedByFullName,
           p.ApprovedAt, p.CreatedAt, p.UpdatedAt
    FROM dbo.MonthlyPurchasePlans p
    JOIN dbo.WarehouseReplicas w ON w.Id = p.WarehouseId
    JOIN dbo.UserReplicas      u ON u.Id = p.CreatedByUserId
    LEFT JOIN dbo.UserReplicas ap ON ap.Id = p.ApprovedByUserId
    WHERE p.Id = @Id;

    SELECT i.Id, i.PlanId, i.SupplierId,
           s.Code AS SupplierCode, s.Name AS SupplierName, s.Email AS SupplierEmail,
           i.MaterialId, m.MaterialCode, m.MaterialName, uom.Code AS UomCode,
           i.CurrentStockSnapshot, i.MinStockLevel, i.AvgMonthlyUsage,
           i.SuggestedQuantity, i.PlannedQuantity, i.UnitPrice, i.PlannedAmount,
           i.OrderedQuantity,
           ISNULL((
               SELECT SUM(pod.ReceivedQuantity)
               FROM dbo.PurchaseOrderPlanLinks l
               JOIN dbo.PurchaseOrderDetails pod ON pod.Id = l.PurchaseOrderDetailId
               WHERE l.PlanItemId = i.Id
           ), 0)
           + ISNULL((
               SELECT SUM(ind.ReceivedQuantity)
               FROM dbo.InboundRequestPlanLinks l
               JOIN dbo.InboundRequestDetails ind ON ind.Id = l.InboundRequestDetailId
               WHERE l.PlanItemId = i.Id
           ), 0) AS ReceivedQuantity,
           i.Note
    FROM dbo.MonthlyPurchasePlanItems i
    JOIN dbo.MaterialReplicas      m   ON m.Id   = i.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    LEFT JOIN dbo.SupplierReplicas s   ON s.Id   = i.SupplierId
    WHERE i.PlanId = @Id
    ORDER BY ISNULL(s.Name, N'ZZZ'), m.MaterialCode;

    -- Các PO đã được sinh ra từ kế hoạch tháng này
    SELECT DISTINCT po.Id, po.PONumber, po.SupplierName, po.Status, po.TotalAmount, po.OrderDate
    FROM dbo.PurchaseOrderPlanLinks l
    JOIN dbo.MonthlyPurchasePlanItems i ON i.Id = l.PlanItemId
    JOIN dbo.PurchaseOrderDetails pod   ON pod.Id = l.PurchaseOrderDetailId
    JOIN dbo.PurchaseOrders po          ON po.Id = pod.PurchaseOrderId
    WHERE i.PlanId = @Id
    ORDER BY po.Id DESC;

    -- Các phiếu nhập đã được sinh ra từ kế hoạch tháng này
    SELECT DISTINCT r.Id, r.RequestNumber, ISNULL(s.Name, N'') AS SupplierName, r.ApprovalStatus AS Status, r.TotalAmount, r.RequestDate
    FROM dbo.InboundRequestPlanLinks l
    JOIN dbo.MonthlyPurchasePlanItems i ON i.Id = l.PlanItemId
    JOIN dbo.InboundRequestDetails d    ON d.Id = l.InboundRequestDetailId
    JOIN dbo.InboundRequests r          ON r.Id = d.InboundRequestId
    LEFT JOIN dbo.SupplierReplicas s    ON s.Id = r.SupplierId
    WHERE i.PlanId = @Id
    ORDER BY r.Id DESC;
END
GO

/* Các liên kết kế hoạch mà một PO đang giữ, kèm mã vật tư của dòng PO.

   Sửa PO xóa sạch dòng hàng cũ (ON DELETE CASCADE cuốn theo liên kết), nên
   phải đọc ra trước rồi dựng lại theo vật tư sau khi ghi dòng mới. */
CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_GetOrderLinksForOrder
    @PurchaseOrderId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT l.PlanItemId,
           d.MaterialId,
           l.Quantity
    FROM   dbo.PurchaseOrderPlanLinks l
    JOIN   dbo.PurchaseOrderDetails d ON d.Id = l.PurchaseOrderDetailId
    WHERE  d.PurchaseOrderId = @PurchaseOrderId
    ORDER BY l.PlanItemId;
END
GO

/* ================================================================ PO MONTH == */

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_Insert
    @PlanCode           NVARCHAR(32),
    @PlanYear           INT,
    @PlanMonth          INT,
    @WarehouseId        INT,
    @TotalPlannedAmount DECIMAL(18,2),
    @Notes              NVARCHAR(1000) = NULL,
    @CreatedByUserId    INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pom_ins;

        INSERT INTO dbo.MonthlyPurchasePlans
            (PlanCode, PlanYear, PlanMonth, WarehouseId, Status, TotalPlannedAmount, Notes, CreatedByUserId)
        VALUES
            (@PlanCode, @PlanYear, @PlanMonth, @WarehouseId, N'Draft', @TotalPlannedAmount, @Notes, @CreatedByUserId);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pom_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_InsertItem
    @PlanId               INT,
    @SupplierId           INT           = NULL,
    @MaterialId           INT,
    @CurrentStockSnapshot DECIMAL(18,4),
    @MinStockLevel        DECIMAL(18,4),
    @AvgMonthlyUsage      DECIMAL(18,4),
    @SuggestedQuantity    DECIMAL(18,4),
    @PlannedQuantity      DECIMAL(18,4),
    @UnitPrice            DECIMAL(18,2),
    @PlannedAmount        DECIMAL(18,2),
    @Note                 NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pomi_ins;

        INSERT INTO dbo.MonthlyPurchasePlanItems
            (PlanId, SupplierId, MaterialId, CurrentStockSnapshot, MinStockLevel,
             AvgMonthlyUsage, SuggestedQuantity, PlannedQuantity, UnitPrice, PlannedAmount, Note)
        VALUES
            (@PlanId, @SupplierId, @MaterialId, @CurrentStockSnapshot, @MinStockLevel,
             @AvgMonthlyUsage, @SuggestedQuantity, @PlannedQuantity, @UnitPrice, @PlannedAmount, @Note);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pomi_ins;
        THROW;
    END CATCH
END
GO

/* Trả lại phần đã đặt khi một đơn mua rời khỏi cuộc chơi.

   Hủy PO không trừ OrderedQuantity, nên kế hoạch 80 + PO 80 + hủy = vẫn đã
   đặt 80, và không ai tạo lại PO cho dòng ấy được nữa. Liên kết bị xóa theo
   CASCADE khi dòng PO biến mất, nên phải trừ TRƯỚC khi xóa. */
CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_ReleaseOrderLinksForOrder
    @PurchaseOrderId INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE pi
    SET    pi.OrderedQuantity =
               CASE WHEN pi.OrderedQuantity - agg.Qty < 0 THEN 0
                    ELSE pi.OrderedQuantity - agg.Qty END
    FROM   dbo.MonthlyPurchasePlanItems pi
    JOIN  (
             SELECT l.PlanItemId, SUM(l.Quantity) AS Qty
             FROM   dbo.PurchaseOrderPlanLinks l
             JOIN   dbo.PurchaseOrderDetails d ON d.Id = l.PurchaseOrderDetailId
             WHERE  d.PurchaseOrderId = @PurchaseOrderId
             GROUP BY l.PlanItemId
          ) agg ON agg.PlanItemId = pi.Id;

    DELETE l
    FROM   dbo.PurchaseOrderPlanLinks l
    JOIN   dbo.PurchaseOrderDetails d ON d.Id = l.PurchaseOrderDetailId
    WHERE  d.PurchaseOrderId = @PurchaseOrderId;

    SELECT @@ROWCOUNT;
END
GO

/* ====================================================== STORED PROCEDURES == */

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_Search
    @PlanYear    INT          = NULL,
    @PlanMonth   INT          = NULL,
    @WarehouseId INT          = NULL,
    @Status      NVARCHAR(24) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PlanCode, p.PlanYear, p.PlanMonth, p.WarehouseId,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           p.Status, p.TotalPlannedAmount, p.Notes,
           u.FullName  AS CreatedByFullName,
           ap.FullName AS ApprovedByFullName,
           p.ApprovedAt, p.CreatedAt,
           ISNULL(agg.ItemCount, 0)  AS ItemCount,
           ISNULL(agg.PlannedQty, 0) AS TotalPlannedQuantity,
           ISNULL(agg.OrderedQty, 0) AS TotalOrderedQuantity,
           ISNULL(agg.ReceivedQty, 0) AS TotalReceivedQuantity
    FROM dbo.MonthlyPurchasePlans p
    JOIN dbo.WarehouseReplicas w ON w.Id = p.WarehouseId
    JOIN dbo.UserReplicas      u ON u.Id = p.CreatedByUserId
    LEFT JOIN dbo.UserReplicas ap ON ap.Id = p.ApprovedByUserId
    OUTER APPLY
    (
        SELECT COUNT(1)               AS ItemCount,
               SUM(i.PlannedQuantity) AS PlannedQty,
               SUM(i.OrderedQuantity) AS OrderedQty,
               ISNULL((
                   SELECT SUM(pod.ReceivedQuantity)
                   FROM dbo.PurchaseOrderPlanLinks l
                   JOIN dbo.PurchaseOrderDetails pod ON pod.Id = l.PurchaseOrderDetailId
                   JOIN dbo.MonthlyPurchasePlanItems i2 ON i2.Id = l.PlanItemId
                   WHERE i2.PlanId = p.Id
               ), 0)
               + ISNULL((
                   SELECT SUM(ind.ReceivedQuantity)
                   FROM dbo.InboundRequestPlanLinks l
                   JOIN dbo.InboundRequestDetails ind ON ind.Id = l.InboundRequestDetailId
                   JOIN dbo.MonthlyPurchasePlanItems i2 ON i2.Id = l.PlanItemId
                   WHERE i2.PlanId = p.Id
               ), 0) AS ReceivedQty
        FROM dbo.MonthlyPurchasePlanItems i
        WHERE i.PlanId = p.Id
    ) agg
    WHERE (@PlanYear    IS NULL OR p.PlanYear    = @PlanYear)
      AND (@PlanMonth   IS NULL OR p.PlanMonth   = @PlanMonth)
      AND (@WarehouseId IS NULL OR p.WarehouseId = @WarehouseId)
      AND (@Status      IS NULL OR p.Status      = @Status)
    ORDER BY p.PlanYear DESC, p.PlanMonth DESC, p.Id DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_Update
    @Id                 INT,
    @TotalPlannedAmount DECIMAL(18,2),
    @Notes              NVARCHAR(1000) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pom_upd;

        UPDATE dbo.MonthlyPurchasePlans
        SET    TotalPlannedAmount = @TotalPlannedAmount,
               Notes              = @Notes,
               UpdatedAt          = SYSUTCDATETIME()
        WHERE  Id = @Id AND Status = N'Draft';

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pom_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseRequests_ChangeStatus
    @Id               INT,
    @FromStatus       NVARCHAR(24),
    @ToStatus         NVARCHAR(24),
    @ActorUserId      INT           = NULL,
    @Reason           NVARCHAR(500) = NULL,
    @ConvertedPoId    INT           = NULL,
    @Now              DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.PurchaseRequests
    SET    Status                   = @ToStatus,
           ApprovedByUserId         = CASE WHEN @ToStatus IN (N'Approved', N'Rejected') THEN @ActorUserId ELSE ApprovedByUserId END,
           ApprovedAt               = CASE WHEN @ToStatus IN (N'Approved', N'Rejected') THEN @Now ELSE ApprovedAt END,
           RejectionReason          = COALESCE(@Reason, RejectionReason),
           ConvertedPurchaseOrderId = COALESCE(@ConvertedPoId, ConvertedPurchaseOrderId),
           UpdatedAt                = @Now
    WHERE  Id = @Id AND Status = @FromStatus;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseRequests_DeleteDetails
    @PurchaseRequestId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_prd_del;

        DELETE FROM dbo.PurchaseRequestDetails WHERE PurchaseRequestId = @PurchaseRequestId;
        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_prd_del;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseRequests_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT pr.Id, pr.PRNumber, pr.RequesterUserId, pr.WarehouseId, pr.RequiredDate,
           pr.Purpose, pr.Status, pr.EstimatedAmount, pr.ApprovedByUserId, pr.ApprovedAt,
           pr.RejectionReason, pr.ConvertedPurchaseOrderId, pr.Notes, pr.CreatedAt, pr.UpdatedAt,
           u.FullName  AS RequesterFullName,
           w.Code      AS WarehouseCode,
           w.Name      AS WarehouseName,
           ap.FullName AS ApprovedByFullName,
           po.PONumber AS ConvertedPONumber
    FROM dbo.PurchaseRequests pr
    JOIN dbo.UserReplicas      u  ON u.Id  = pr.RequesterUserId
    JOIN dbo.WarehouseReplicas w  ON w.Id  = pr.WarehouseId
    LEFT JOIN dbo.UserReplicas          ap ON ap.Id = pr.ApprovedByUserId
    LEFT JOIN dbo.PurchaseOrders po ON po.Id = pr.ConvertedPurchaseOrderId
    WHERE pr.Id = @Id;

    SELECT d.Id, d.PurchaseRequestId, d.LineNumber, d.MaterialId, d.SuggestedSupplierId,
           d.RequestedQuantity, d.EstimatedUnitPrice, d.LineAmount, d.Note,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode,
           s.Code AS SupplierCode, s.Name AS SupplierName
    FROM dbo.PurchaseRequestDetails d
    JOIN dbo.MaterialReplicas      m   ON m.Id   = d.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    LEFT JOIN dbo.SupplierReplicas s   ON s.Id   = d.SuggestedSupplierId
    WHERE d.PurchaseRequestId = @Id
    ORDER BY d.LineNumber;
END
GO

/* ======================================================= PURCHASE REQUESTS == */

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseRequests_Insert
    @PRNumber        NVARCHAR(32),
    @RequesterUserId INT,
    @WarehouseId     INT,
    @RequiredDate    DATE           = NULL,
    @Purpose         NVARCHAR(500),
    @Status          NVARCHAR(24),
    @EstimatedAmount DECIMAL(18,2),
    @Notes           NVARCHAR(1000) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pr_ins;

        INSERT INTO dbo.PurchaseRequests
            (PRNumber, RequesterUserId, WarehouseId, RequiredDate, Purpose, Status, EstimatedAmount, Notes)
        VALUES
            (@PRNumber, @RequesterUserId, @WarehouseId, @RequiredDate, @Purpose, @Status, @EstimatedAmount, @Notes);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pr_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseRequests_InsertDetail
    @PurchaseRequestId   INT,
    @LineNumber          INT,
    @MaterialId          INT,
    @SuggestedSupplierId INT           = NULL,
    @RequestedQuantity   DECIMAL(18,4),
    @EstimatedUnitPrice  DECIMAL(18,2),
    @LineAmount          DECIMAL(18,2),
    @Note                NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_prd_ins;

        INSERT INTO dbo.PurchaseRequestDetails
            (PurchaseRequestId, LineNumber, MaterialId, SuggestedSupplierId,
             RequestedQuantity, EstimatedUnitPrice, LineAmount, Note)
        VALUES
            (@PurchaseRequestId, @LineNumber, @MaterialId, @SuggestedSupplierId,
             @RequestedQuantity, @EstimatedUnitPrice, @LineAmount, @Note);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_prd_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseRequests_Search
    @Status          NVARCHAR(24)  = NULL,
    @WarehouseId     INT           = NULL,
    @RequesterUserId INT           = NULL,
    @PrNumber        NVARCHAR(200) = NULL,   -- cột PR Number
    @Purpose         NVARCHAR(200) = NULL,   -- cột Purpose
    @Requester       NVARCHAR(200) = NULL,   -- cột Requester
    @Offset          INT           = 0,
    @PageSize        INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    /* Mỗi cột một tham số thay cho một ô tìm kiếm gộp: ô gộp OR qua nhiều cột
       nên quét toàn bảng, còn các tham số này AND với nhau. */
    DECLARE @NumberLike    NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@PrNumber)),  N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@PrNumber))  + N'%' END;
    DECLARE @PurposeLike   NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Purpose)),   N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Purpose))   + N'%' END;
    DECLARE @RequesterLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Requester)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Requester)) + N'%' END;

    SELECT COUNT(1)
    FROM dbo.PurchaseRequests pr
    JOIN dbo.UserReplicas fu ON fu.Id = pr.RequesterUserId
    WHERE (@Status          IS NULL OR pr.Status          = @Status)
      AND (@WarehouseId     IS NULL OR pr.WarehouseId     = @WarehouseId)
      AND (@RequesterUserId IS NULL OR pr.RequesterUserId = @RequesterUserId)
      AND (@NumberLike      IS NULL OR pr.PRNumber LIKE @NumberLike)
      AND (@PurposeLike     IS NULL OR pr.Purpose  LIKE @PurposeLike)
      AND (@RequesterLike   IS NULL OR fu.FullName LIKE @RequesterLike);

    SELECT pr.Id, pr.PRNumber, pr.RequesterUserId, pr.WarehouseId, pr.RequiredDate,
           pr.Purpose, pr.Status, pr.EstimatedAmount, pr.ApprovedByUserId, pr.ApprovedAt,
           pr.RejectionReason, pr.ConvertedPurchaseOrderId, pr.Notes, pr.CreatedAt, pr.UpdatedAt,
           u.FullName  AS RequesterFullName,
           w.Code      AS WarehouseCode,
           w.Name      AS WarehouseName,
           ap.FullName AS ApprovedByFullName,
           po.PONumber AS ConvertedPONumber,
           (SELECT COUNT(1) FROM dbo.PurchaseRequestDetails d WHERE d.PurchaseRequestId = pr.Id) AS LineCount
    FROM dbo.PurchaseRequests pr
    JOIN dbo.UserReplicas      u  ON u.Id  = pr.RequesterUserId
    JOIN dbo.WarehouseReplicas w  ON w.Id  = pr.WarehouseId
    LEFT JOIN dbo.UserReplicas          ap ON ap.Id = pr.ApprovedByUserId
    LEFT JOIN dbo.PurchaseOrders po ON po.Id = pr.ConvertedPurchaseOrderId
    WHERE (@Status          IS NULL OR pr.Status          = @Status)
      AND (@WarehouseId     IS NULL OR pr.WarehouseId     = @WarehouseId)
      AND (@RequesterUserId IS NULL OR pr.RequesterUserId = @RequesterUserId)
      AND (@NumberLike      IS NULL OR pr.PRNumber LIKE @NumberLike)
      AND (@PurposeLike     IS NULL OR pr.Purpose  LIKE @PurposeLike)
      AND (@RequesterLike   IS NULL OR u.FullName  LIKE @RequesterLike)
    ORDER BY pr.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseRequests_Update
    @Id              INT,
    @WarehouseId     INT,
    @RequiredDate    DATE           = NULL,
    @Purpose         NVARCHAR(500),
    @EstimatedAmount DECIMAL(18,2),
    @Notes           NVARCHAR(1000) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pr_upd;

        UPDATE dbo.PurchaseRequests
        SET    WarehouseId     = @WarehouseId,
               RequiredDate    = @RequiredDate,
               Purpose         = @Purpose,
               EstimatedAmount = @EstimatedAmount,
               Notes           = @Notes,
               UpdatedAt       = SYSUTCDATETIME()
        WHERE  Id = @Id AND Status = N'Draft';

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pr_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_ChangeStatus
    @PurchaseOrderId INT,
    @FromStatus      NVARCHAR(24),
    @ToStatus        NVARCHAR(24),
    @Now             DATETIME2(3),
    @CancelReason    NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.PurchaseOrders
    SET    Status       = @ToStatus,
           CancelReason = COALESCE(@CancelReason, CancelReason),
           SubmittedAt  = CASE WHEN @ToStatus = N'Submitted' THEN @Now ELSE SubmittedAt END,
           SentAt       = CASE WHEN @ToStatus = N'Sent'      THEN @Now ELSE SentAt END,
           CompletedAt  = CASE WHEN @ToStatus = N'Completed' THEN @Now ELSE CompletedAt END,
           UpdatedAt    = SYSUTCDATETIME()
    WHERE  Id = @PurchaseOrderId AND Status = @FromStatus;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_DeleteDetails
    @PurchaseOrderId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pod_del;

        DELETE FROM dbo.PurchaseOrderDetails WHERE PurchaseOrderId = @PurchaseOrderId;
        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pod_del;
        THROW;
    END CATCH
END
GO

/* ------ 5. SP đọc PO trả thêm ShortageReasonId của dòng ---------------------
   Bản mới nhất nằm ở file 34; chép lại nguyên văn và chỉ thêm 1 cột, để
   ReceivingService.ConfirmAsync biết dòng nào đã có lý do khi đóng đơn thiếu. */

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT po.Id, po.PONumber, po.SupplierId, po.SupplierName, po.SupplierCode, po.SupplierEmail,
           po.WarehouseId, po.BinId, po.OrderDate, po.ExpectedDate,
           po.Status, po.TotalAmount, po.Notes, po.CancelReason, po.CancelRejectedBecause,
           po.CreatedByUserId, po.SubmittedAt, po.SentAt, po.CompletedAt,
           po.CreatedAt, po.UpdatedAt, po.RowVersion,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           b.Code AS BinCode,
           u.UserName AS CreatedByUserName, u.FullName AS CreatedByFullName
    FROM dbo.PurchaseOrders po
    JOIN dbo.WarehouseReplicas w        ON w.Id = po.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = po.BinId
    JOIN dbo.UserReplicas u             ON u.Id = po.CreatedByUserId
    WHERE po.Id = @Id;

    SELECT d.Id, d.PurchaseOrderId, d.LineNumber, d.MaterialId,
           d.OrderedQuantity, d.ReceivedQuantity, d.UnitPrice, d.LineAmount,
           d.PackingRequired, d.MasterMaterialSize, d.Note, d.CreatedAt, d.UpdatedAt,
           d.ShortageReasonId, d.PackageCount,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode
    FROM dbo.PurchaseOrderDetails d
    JOIN dbo.MaterialReplicas m        ON m.Id   = d.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    WHERE d.PurchaseOrderId = @Id
    ORDER BY d.LineNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetByNumber
    @PONumber NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Id INT;
    SELECT @Id = Id FROM dbo.PurchaseOrders WHERE PONumber = @PONumber;

    EXEC dbo.usp_Purchasing_GetById @Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetForUpdate
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT po.Id, po.PONumber, po.SupplierId, po.SupplierName, po.SupplierCode, po.SupplierEmail,
           po.WarehouseId, po.BinId, po.OrderDate, po.ExpectedDate,
           po.Status, po.TotalAmount, po.Notes, po.CancelReason, po.CancelRejectedBecause,
           po.CreatedByUserId, po.SubmittedAt, po.SentAt, po.CompletedAt,
           po.CreatedAt, po.UpdatedAt, po.RowVersion,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           b.Code AS BinCode,
           u.UserName AS CreatedByUserName, u.FullName AS CreatedByFullName
    FROM dbo.PurchaseOrders po WITH (UPDLOCK, ROWLOCK)
    JOIN dbo.WarehouseReplicas w        ON w.Id = po.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = po.BinId
    JOIN dbo.UserReplicas u             ON u.Id = po.CreatedByUserId
    WHERE po.Id = @Id;

    SELECT d.Id, d.PurchaseOrderId, d.LineNumber, d.MaterialId,
           d.OrderedQuantity, d.ReceivedQuantity, d.UnitPrice, d.LineAmount,
           d.PackingRequired, d.MasterMaterialSize, d.Note, d.CreatedAt, d.UpdatedAt,
           d.ShortageReasonId, d.PackageCount,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode
    FROM dbo.PurchaseOrderDetails d
    JOIN dbo.MaterialReplicas m        ON m.Id   = d.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    WHERE d.PurchaseOrderId = @Id
    ORDER BY d.LineNumber;
END
GO

/* ========================================================= PURCHASE ORDERS == */

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_Insert
    @PONumber        NVARCHAR(32),
    @SupplierId      INT            = NULL,
    @SupplierName    NVARCHAR(200),
    @SupplierCode    NVARCHAR(32)   = NULL,
    @SupplierEmail   NVARCHAR(200)  = NULL,
    @WarehouseId     INT,
    @BinId           INT            = NULL,
    @OrderDate       DATE,
    @ExpectedDate    DATE           = NULL,
    @Status          NVARCHAR(24),
    @TotalAmount     DECIMAL(18,2),
    @Notes           NVARCHAR(1000) = NULL,
    @CreatedByUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_po_ins;

        INSERT INTO dbo.PurchaseOrders
            (PONumber, SupplierId, SupplierName, SupplierCode, SupplierEmail, WarehouseId, BinId,
             OrderDate, ExpectedDate, Status, TotalAmount, Notes, CreatedByUserId)
        VALUES
            (@PONumber, @SupplierId, @SupplierName, @SupplierCode, @SupplierEmail, @WarehouseId, @BinId,
             @OrderDate, @ExpectedDate, @Status, @TotalAmount, @Notes, @CreatedByUserId);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_po_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_InsertDetail
    @PurchaseOrderId    INT,
    @LineNumber         INT,
    @MaterialId         INT,
    @OrderedQuantity    DECIMAL(18,4),
    @UnitPrice          DECIMAL(18,2),
    @LineAmount         DECIMAL(18,2),
    @PackingRequired    BIT,
    @MasterMaterialSize DECIMAL(18,4),
    @Note               NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_pod_ins;

        INSERT INTO dbo.PurchaseOrderDetails
            (PurchaseOrderId, LineNumber, MaterialId, OrderedQuantity, UnitPrice,
             LineAmount, PackingRequired, MasterMaterialSize, Note)
        VALUES
            (@PurchaseOrderId, @LineNumber, @MaterialId, @OrderedQuantity, @UnitPrice,
             @LineAmount, @PackingRequired, @MasterMaterialSize, @Note);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_pod_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_Search
    @Status          NVARCHAR(24)  = NULL,
    @WarehouseId     INT           = NULL,
    @CreatedByUserId INT           = NULL,
    @PoNumber        NVARCHAR(200) = NULL,   -- cột PO Number
    @Supplier        NVARCHAR(200) = NULL,   -- cột Supplier
    @CreatedBy       NVARCHAR(200) = NULL,   -- cột Created By
    @SortBy          NVARCHAR(64)  = NULL,
    @SortDesc        BIT           = 0,
    @Offset          INT           = 0,
    @PageSize        INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    /* Mỗi cột một tham số thay cho một ô tìm kiếm gộp: ô gộp OR qua nhiều cột
       nên quét toàn bảng, còn các tham số này AND với nhau. */
    DECLARE @PoLike        NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@PoNumber)),  N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@PoNumber))  + N'%' END;
    DECLARE @SupplierLike  NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Supplier)),  N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Supplier))  + N'%' END;
    DECLARE @CreatedByLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@CreatedBy)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@CreatedBy)) + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'ponumber', N'suppliername', N'orderdate', N'expecteddate', N'status', N'totalamount', N'createdat')
        SET @SortKey = N'createdat';

    SELECT COUNT(1)
    FROM dbo.PurchaseOrders po
    JOIN dbo.UserReplicas cu ON cu.Id = po.CreatedByUserId
    WHERE (@Status          IS NULL OR po.Status          = @Status)
      AND (@WarehouseId     IS NULL OR po.WarehouseId     = @WarehouseId)
      AND (@CreatedByUserId IS NULL OR po.CreatedByUserId = @CreatedByUserId)
      AND (@PoLike          IS NULL OR po.PONumber     LIKE @PoLike)
      AND (@SupplierLike    IS NULL OR po.SupplierName LIKE @SupplierLike)
      AND (@CreatedByLike   IS NULL OR cu.FullName LIKE @CreatedByLike OR cu.UserName LIKE @CreatedByLike);

    DECLARE @PageOrders TABLE
    (
        RowNum INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Id     INT               NOT NULL
    );

    INSERT INTO @PageOrders (Id)
    SELECT po.Id
    FROM dbo.PurchaseOrders po
    JOIN dbo.UserReplicas cu ON cu.Id = po.CreatedByUserId
    WHERE (@Status          IS NULL OR po.Status          = @Status)
      AND (@WarehouseId     IS NULL OR po.WarehouseId     = @WarehouseId)
      AND (@CreatedByUserId IS NULL OR po.CreatedByUserId = @CreatedByUserId)
      AND (@PoLike          IS NULL OR po.PONumber     LIKE @PoLike)
      AND (@SupplierLike    IS NULL OR po.SupplierName LIKE @SupplierLike)
      AND (@CreatedByLike   IS NULL OR cu.FullName LIKE @CreatedByLike OR cu.UserName LIKE @CreatedByLike)
    ORDER BY
        CASE WHEN @SortKey = N'ponumber'     AND @SortDesc = 0 THEN po.PONumber     END ASC,
        CASE WHEN @SortKey = N'ponumber'     AND @SortDesc = 1 THEN po.PONumber     END DESC,
        CASE WHEN @SortKey = N'suppliername' AND @SortDesc = 0 THEN po.SupplierName END ASC,
        CASE WHEN @SortKey = N'suppliername' AND @SortDesc = 1 THEN po.SupplierName END DESC,
        CASE WHEN @SortKey = N'orderdate'    AND @SortDesc = 0 THEN po.OrderDate    END ASC,
        CASE WHEN @SortKey = N'orderdate'    AND @SortDesc = 1 THEN po.OrderDate    END DESC,
        CASE WHEN @SortKey = N'expecteddate' AND @SortDesc = 0 THEN po.ExpectedDate END ASC,
        CASE WHEN @SortKey = N'expecteddate' AND @SortDesc = 1 THEN po.ExpectedDate END DESC,
        CASE WHEN @SortKey = N'status'       AND @SortDesc = 0 THEN po.Status       END ASC,
        CASE WHEN @SortKey = N'status'       AND @SortDesc = 1 THEN po.Status       END DESC,
        CASE WHEN @SortKey = N'totalamount'  AND @SortDesc = 0 THEN po.TotalAmount  END ASC,
        CASE WHEN @SortKey = N'totalamount'  AND @SortDesc = 1 THEN po.TotalAmount  END DESC,
        CASE WHEN @SortKey = N'createdat'    AND @SortDesc = 0 THEN po.CreatedAt    END ASC,
        CASE WHEN @SortKey = N'createdat'    AND @SortDesc = 1 THEN po.CreatedAt    END DESC,
        po.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT po.Id, po.PONumber, po.SupplierId, po.SupplierName, po.SupplierCode, po.SupplierEmail,
           po.WarehouseId, po.BinId, po.OrderDate, po.ExpectedDate,
           po.Status, po.TotalAmount, po.Notes, po.CancelReason, po.CancelRejectedBecause,
           po.CreatedByUserId, po.SubmittedAt, po.SentAt, po.CompletedAt,
           po.CreatedAt, po.UpdatedAt, po.RowVersion,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           b.Code AS BinCode,
           u.UserName AS CreatedByUserName, u.FullName AS CreatedByFullName
    FROM @PageOrders p
    JOIN dbo.PurchaseOrders po   ON po.Id = p.Id
    JOIN dbo.WarehouseReplicas w        ON w.Id  = po.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = po.BinId
    JOIN dbo.UserReplicas u             ON u.Id  = po.CreatedByUserId
    ORDER BY p.RowNum;

    SELECT d.Id, d.PurchaseOrderId, d.LineNumber, d.MaterialId,
           d.OrderedQuantity, d.ReceivedQuantity, d.UnitPrice, d.LineAmount,
           d.PackingRequired, d.MasterMaterialSize, d.Note, d.CreatedAt, d.UpdatedAt,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode
    FROM @PageOrders p
    JOIN dbo.PurchaseOrderDetails d ON d.PurchaseOrderId = p.Id
    JOIN dbo.MaterialReplicas m            ON m.Id   = d.MaterialId
    JOIN dbo.UnitReplicas uom     ON uom.Id = m.UomId
    ORDER BY d.PurchaseOrderId, d.LineNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_Update
    @Id            INT,
    @SupplierId    INT            = NULL,
    @SupplierName  NVARCHAR(200),
    @SupplierCode  NVARCHAR(32)   = NULL,
    @SupplierEmail NVARCHAR(200)  = NULL,
    @WarehouseId   INT,
    @BinId         INT            = NULL,
    @OrderDate     DATE,
    @ExpectedDate  DATE           = NULL,
    @Notes         NVARCHAR(1000) = NULL,
    @TotalAmount   DECIMAL(18,2),
    @RowVersion    VARBINARY(8)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_po_upd;

        UPDATE dbo.PurchaseOrders
        SET    SupplierId    = @SupplierId,
               SupplierName  = @SupplierName,
               SupplierCode  = @SupplierCode,
               SupplierEmail = @SupplierEmail,
               WarehouseId   = @WarehouseId,
               BinId         = @BinId,
               OrderDate     = @OrderDate,
               ExpectedDate  = @ExpectedDate,
               Notes         = @Notes,
               TotalAmount   = @TotalAmount,
               UpdatedAt     = SYSUTCDATETIME()
        WHERE  Id = @Id AND RowVersion = @RowVersion;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_po_upd;
        THROW;
    END CATCH
END
GO

