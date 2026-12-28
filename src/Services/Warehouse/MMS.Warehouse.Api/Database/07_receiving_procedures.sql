/* Stored procedure nhan hang, tach tu ban monolith. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequestDetails_SetShortageReason
    @Id               INT,
    @ShortageReasonId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.InboundOrderLines
    SET    ShortageReasonId = @ShortageReasonId
    WHERE  Id = @Id;

    SELECT @@ROWCOUNT;
END
GO

/* ---------------------- Chuyển Expected -> Available khi kho xác nhận nhận -- */
CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_ActivateExpectedPackages
    @RequestNumber    NVARCHAR(32),
    @MaterialId       INT,
    @LotId            INT,
    @AcceptedQuantity DECIMAL(18,4),
    @Now              DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Prefix NVARCHAR(36) = @RequestNumber + N'-%';
    DECLARE @Remaining DECIMAL(18,4) = @AcceptedQuantity;
    DECLARE @ActivatedQty DECIMAL(18,4) = 0;
    DECLARE @PkgId INT;
    DECLARE @PkgQty DECIMAL(18,4);

    DECLARE pkg_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT Id, Quantity
        FROM dbo.Packages
        WHERE PackageNumber LIKE @Prefix
          AND MaterialId = @MaterialId
          AND Status = N'Expected'
        ORDER BY PackageNumber ASC;

    OPEN pkg_cursor;
    FETCH NEXT FROM pkg_cursor INTO @PkgId, @PkgQty;

    WHILE @@FETCH_STATUS = 0 AND @Remaining > 0
    BEGIN
        IF @PkgQty <= @Remaining
        BEGIN
            UPDATE dbo.Packages
            SET    Status     = N'Available',
                   LotId      = @LotId,
                   ReceivedAt = @Now,
                   UpdatedAt  = @Now
            WHERE  Id = @PkgId AND Status = N'Expected';

            SET @Remaining    = @Remaining - @PkgQty;
            SET @ActivatedQty = @ActivatedQty + @PkgQty;
        END
        ELSE
        BEGIN
            -- Nhận lẻ 1 phần kiện: giảm kiện Expected còn lại để đợt sau nhận tiếp (hoặc đánh dấu phần nhận)
            UPDATE dbo.Packages
            SET    Quantity   = @Remaining,
                   Status     = N'Available',
                   LotId      = @LotId,
                   ReceivedAt = @Now,
                   UpdatedAt  = @Now
            WHERE  Id = @PkgId AND Status = N'Expected';

            SET @ActivatedQty = @ActivatedQty + @Remaining;
            SET @Remaining    = 0;
        END

        FETCH NEXT FROM pkg_cursor INTO @PkgId, @PkgQty;
    END

    CLOSE pkg_cursor;
    DEALLOCATE pkg_cursor;

    SELECT @ActivatedQty AS ActivatedQuantity;
END
GO

/* ------------------------------------ Dọn kiện Expected khi Hủy phần còn lại */
CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_CancelExpectedPackages
    @RequestNumber NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Prefix NVARCHAR(36) = @RequestNumber + N'-%';

    DELETE FROM dbo.Packages
    WHERE PackageNumber LIKE @Prefix
      AND Status = N'Expected';

    SELECT @@ROWCOUNT AS AffectedRows;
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

    UPDATE dbo.InboundOrders
    SET    ApprovalStatus = @NewStatus,
           SubmittedAt    = CASE WHEN @NewStatus = N'Submitted' THEN @Now ELSE SubmittedAt END,
           ClosingReason  = COALESCE(@ClosingReason, ClosingReason),
           UpdatedAt      = @Now
    WHERE  Id = @Id AND ApprovalStatus = @ExpectedStatus;

    SELECT @@ROWCOUNT;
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
           ir.SubmittedAt, ir.SentAt, ir.CompletedAt, ir.ReceivedByUserId, ir.ClosingReason, ir.CreatedAt,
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
           ISNULL((SELECT SUM(det.ReceivedQuantity) FROM dbo.InboundOrderLines det WHERE det.InboundRequestId = ir.Id), 0) AS TotalReceivedQuantity
    FROM dbo.InboundOrders ir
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
           l.LotNumber
    FROM dbo.InboundOrderLines det
    JOIN dbo.InboundOrders ir  ON ir.Id  = det.InboundRequestId
    JOIN dbo.MaterialReplicas       m   ON m.Id   = det.MaterialId
    JOIN dbo.UnitReplicas  uom ON uom.Id = m.UomId
    LEFT JOIN dbo.CategoryReplicas c  ON c.Id  = m.CategoryId
    LEFT JOIN dbo.WarehouseReplicas         lw ON lw.Id = COALESCE(det.WarehouseId, ir.WarehouseId)
    LEFT JOIN dbo.BinReplicas      lb ON lb.Id = COALESCE(det.BinId, m.DefaultBinId, ir.BinId)
    LEFT JOIN dbo.InventoryLots      l  ON l.Id  = det.LotId
    LEFT JOIN dbo.ShortageReasonReplicas    sr ON sr.Id = det.ShortageReasonId
    WHERE det.InboundRequestId = @Id
    ORDER BY det.LineNumber;

    /* Phieu nhap khong co buoc duyet; giu tap ket qua rong cho dung hop dong. */
    SELECT 0 AS Id WHERE 1 = 0;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_GetPackages
    @RequestNumber NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Prefix NVARCHAR(36) = @RequestNumber + N'-%';

    SELECT p.Id, p.PackageNumber, p.MaterialId, m.MaterialCode, m.MaterialName,
           w.Code AS WarehouseCode, b.Code AS BinCode,
           l.LotNumber, l.ReceiptDate AS LotReceiptDate,
           p.Quantity, p.Status
    FROM dbo.Packages p
    JOIN dbo.MaterialReplicas      m ON m.Id = p.MaterialId
    JOIN dbo.WarehouseReplicas     w ON w.Id = p.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = p.BinId
    LEFT JOIN dbo.InventoryLots l ON l.Id = p.LotId
    WHERE p.PackageNumber LIKE @Prefix
    ORDER BY p.PackageNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_InsertAvailablePackage
    @PackageNumber NVARCHAR(48),
    @MaterialId    INT,
    @WarehouseId   INT,
    @BinId         INT           = NULL,
    @LotId         INT,
    @Quantity      DECIMAL(18,4),
    @ReceivedAt    DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.Packages
        (PackageNumber, MaterialId, WarehouseId, BinId, LotId, Quantity, Status, ReceivedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@PackageNumber, @MaterialId, @WarehouseId, @BinId, @LotId, @Quantity, N'Available', @ReceivedAt);
END
GO

/* ------------------------------------ Sinh Package QR trạng thái Expected -- */
CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_InsertExpectedPackage
    @PackageNumber NVARCHAR(48),
    @MaterialId    INT,
    @WarehouseId   INT,
    @BinId         INT           = NULL,
    @Quantity      DECIMAL(18,4),
    @CreatedAt     DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_inb_exp_pkg;

        INSERT INTO dbo.Packages
            (PackageNumber, MaterialId, WarehouseId, BinId, LotId, Quantity, Status, CreatedAt)
        VALUES
            (@PackageNumber, @MaterialId, @WarehouseId, @BinId, NULL, @Quantity, N'Expected', @CreatedAt);

        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_inb_exp_pkg;
        THROW;
    END CATCH
END
GO

/* =============================================================================
   60_inbound_receive_bounds.sql
   B13: nhận hàng của yêu cầu nhập kho phải có khóa và có trần.

   Hai người cùng bấm "xác nhận nhận hàng" trên một yêu cầu: cả hai đọc số đã
   nhận cũ, cả hai cộng thêm phần của mình, và dòng kết thúc với số nhận lớn
   hơn số yêu cầu. Với READ_COMMITTED_SNAPSHOT thì câu SELECT không chờ nhau,
   nên đọc-rồi-ghi mà không khóa là đọc-rồi-ghi-đè.

   Hai lớp chặn:
     1. usp_InboundRequests_Lock — giữ khóa dòng phiếu suốt giao dịch, để hai
        lần xác nhận xếp hàng.
     2. Điều kiện trần ngay trong câu UPDATE — vẫn đúng kể cả khi có đường nào
        đó quên khóa. Trả về số dòng để người gọi biết mình đã lỡ nhịp.
   ============================================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_Lock
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    /* Chỉ lấy khóa, không trả dữ liệu: phần đọc vẫn đi qua
       usp_InboundRequests_GetById như cũ. */
    SELECT TOP (1) r.Id
    FROM   dbo.InboundOrders r WITH (UPDLOCK, ROWLOCK)
    WHERE  r.Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_MarkLineReceived
    @DetailId         INT,
    @ReceivedQuantity DECIMAL(18,4),
    @LotId            INT           = NULL,
    @RejectedQuantity DECIMAL(18,4) = 0,
    @DamagedQuantity  DECIMAL(18,4) = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_inb_line;

        UPDATE dbo.InboundOrderLines
        SET    ReceivedQuantity = ReceivedQuantity + @ReceivedQuantity,
               RejectedQuantity = RejectedQuantity + @RejectedQuantity,
               DamagedQuantity  = DamagedQuantity  + @DamagedQuantity,
               LotId            = COALESCE(@LotId, LotId)
        WHERE  Id = @DetailId
           /* Trần: đã nhận + loại + hỏng + phần mới không vượt số yêu cầu.
              Điều kiện nằm trong chính câu UPDATE nên hai giao dịch song song
              không thể cùng thỏa. */
          AND  ReceivedQuantity + RejectedQuantity + DamagedQuantity
               + @ReceivedQuantity + @RejectedQuantity + @DamagedQuantity
               <= RequestedQuantity;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_inb_line;
        THROW;
    END CATCH
END
GO

/* ------------------- Cập nhật tiến độ nhận: PartiallyReceived | Completed -- */
CREATE OR ALTER PROCEDURE dbo.usp_InboundRequests_UpdateReceivingProgress
    @Id                 INT,
    @NewReceivingStatus NVARCHAR(24),
    @ReceivedByUserId   INT,
    @Now                DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_inb_prog;

        UPDATE dbo.InboundOrders
        SET    ReceivingStatus  = @NewReceivingStatus,
               ApprovalStatus   = CASE
                                      WHEN ApprovalStatus IN (N'Sent', N'PartiallyReceived')
                                          THEN @NewReceivingStatus
                                      ELSE ApprovalStatus
                                  END,
               CompletedAt      = CASE
                                      WHEN @NewReceivingStatus = N'Completed' THEN @Now
                                      ELSE CompletedAt
                                  END,
               ReceivedByUserId = @ReceivedByUserId,
               UpdatedAt        = @Now
        WHERE  Id = @Id
          AND  ApprovalStatus IN (N'Sent', N'PartiallyReceived', N'GPSApproved')
          AND  ReceivingStatus <> N'Completed';

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_inb_prog;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_SuggestItems
    @WarehouseId INT,
    @LookbackFromUtc DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT m.Id           AS MaterialId,
           m.MaterialCode,
           m.MaterialName,
           uom.Code       AS UomCode,
           m.SupplierId,
           m.StandardPrice AS UnitPrice,
           ISNULL(b.OnHandQuantity, 0) AS CurrentStock,
           ISNULL(m.MinStockLevel, 0)  AS MinStockLevel,
           ISNULL(expPkg.ExpectedQty, 0) + ISNULL(inbExp.IncomingQty, 0) AS ExpectedQuantity,
           ROUND(ISNULL(usage.TotalOut, 0) / 3.0, 2) AS AvgMonthlyUsage,
           CASE
               WHEN (ISNULL(m.MinStockLevel, 0) + ROUND(ISNULL(usage.TotalOut, 0) / 3.0, 0))
                    - (ISNULL(b.OnHandQuantity, 0) + ISNULL(expPkg.ExpectedQty, 0) + ISNULL(inbExp.IncomingQty, 0)) > 0
               THEN (ISNULL(m.MinStockLevel, 0) + ROUND(ISNULL(usage.TotalOut, 0) / 3.0, 0))
                    - (ISNULL(b.OnHandQuantity, 0) + ISNULL(expPkg.ExpectedQty, 0) + ISNULL(inbExp.IncomingQty, 0))
               ELSE 0
           END AS SuggestedQuantity
    FROM dbo.MaterialReplicas m
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    LEFT JOIN dbo.InventoryBalances b
           ON b.MaterialId = m.Id AND b.WarehouseId = @WarehouseId
    OUTER APPLY
    (
        SELECT SUM(p.Quantity) AS ExpectedQty
        FROM dbo.Packages p
        LEFT JOIN dbo.ReceivingOrders po ON po.Id = p.PurchaseOrderId
        WHERE p.MaterialId = m.Id AND p.WarehouseId = @WarehouseId AND p.Status = N'Expected'
          AND (po.Id IS NULL OR po.Status NOT IN (N'Cancelled', N'Completed'))
    ) expPkg
    OUTER APPLY
    (
        /* Hàng đang về từ Inbound Orders tạo trực tiếp (không liên kết PO),
           để không cộng trùng với kiện Expected đã sinh từ PurchaseOrders. */
        SELECT SUM(CASE
                       WHEN det.RequestedQuantity - det.ReceivedQuantity > 0
                       THEN det.RequestedQuantity - det.ReceivedQuantity
                       ELSE 0
                   END) AS IncomingQty
        FROM dbo.InboundOrderLines det
        JOIN dbo.InboundOrders ir ON ir.Id = det.InboundRequestId
        WHERE det.MaterialId = m.Id
          AND COALESCE(det.WarehouseId, ir.WarehouseId) = @WarehouseId
          AND ir.ApprovalStatus IN (N'Sent', N'PartiallyReceived')
          AND ir.ReceivingStatus IN (N'NotStarted', N'PartiallyReceived')
          AND ir.PurchaseOrderId IS NULL
          AND (ir.ReferencePoNumber IS NULL OR LTRIM(RTRIM(ir.ReferencePoNumber)) = N'')
    ) inbExp
    OUTER APPLY
    (
        SELECT SUM(g.QuantityOut) AS TotalOut
        FROM dbo.InventoryLedger g
        WHERE g.MaterialId = m.Id
          AND g.WarehouseId = @WarehouseId
          AND g.TransactionType = N'GoodsIssue'
          AND g.CreatedAt >= @LookbackFromUtc
    ) usage
    WHERE m.IsActive = 1
    ORDER BY
        CASE WHEN ISNULL(b.OnHandQuantity, 0) < ISNULL(m.MinStockLevel, 0) THEN 0 ELSE 1 END,
        m.MaterialCode;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseOrderDetails_SetShortageReason
    @Id               INT,
    @ShortageReasonId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.ReceivingOrderLines
    SET    ShortageReasonId = @ShortageReasonId
    WHERE  Id = @Id;

    SELECT @@ROWCOUNT;
END
GO

/* =============================================================================
   63_po_suggestions_and_plan_links.sql
   E34: hủy PO làm sai gợi ý mua và kế hoạch tháng.

   Hai gợi ý mua trừ đi "hàng đang về" bằng cách cộng mọi kiện Expected của vật
   tư ở kho đó. Kiện Expected sinh ra lúc gửi đơn cho nhà cung cấp và KHÔNG
   biến mất khi đơn bị hủy hay đóng, nên hàng không bao giờ về vẫn được tính là
   đang về: hệ thống thôi không nhắc mua nữa, và kho hết hàng trong im lặng.
   Lọc ngay trong procedure nên dữ liệu cũ cũng được xử lý, không cần đi dọn.

   Gợi ý mua còn một chỗ sai riêng: khi hàng đang về đã đủ, nhánh ELSE quay về
   `Min - tồn` và vẫn đề xuất mua thêm. Min 100, tồn 50, đang về 150 thì đáng
   lẽ gợi ý 0, nó lại gợi ý 50.

   Và AddOrderLink cộng OrderedQuantity vô điều kiện: hai request tạo PO song
   song từ một dòng kế hoạch đều thành công, kế hoạch 80 thành đã đặt 160.
   ============================================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_PurchaseRequests_GetLowStockSuggestions
    @WarehouseId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT m.Id             AS MaterialId,
           m.MaterialCode,
           m.MaterialName,
           uom.Code         AS UomCode,
           m.StandardPrice,
           ISNULL(b.OnHandQuantity, 0) AS CurrentStock,
           ISNULL(m.MinStockLevel, 0)  AS MinStockLevel,
           ISNULL(expPkg.ExpectedQty, 0) AS ExpectedQuantity,
           /* Hàng đang về đã đủ thì không gợi ý gì. Nhánh ELSE cũ bỏ qua phần
              đang về và vẫn đòi mua thêm. */
           CASE
               WHEN (ISNULL(m.MinStockLevel, 0) * 2) - (ISNULL(b.OnHandQuantity, 0) + ISNULL(expPkg.ExpectedQty, 0)) > 0
               THEN (ISNULL(m.MinStockLevel, 0) * 2) - (ISNULL(b.OnHandQuantity, 0) + ISNULL(expPkg.ExpectedQty, 0))
               ELSE 0
           END AS SuggestedQuantity
    FROM dbo.MaterialReplicas m
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    LEFT JOIN dbo.InventoryBalances b
           ON b.MaterialId = m.Id AND b.WarehouseId = @WarehouseId
    OUTER APPLY
    (
        SELECT SUM(p.Quantity) AS ExpectedQty
        FROM dbo.Packages p
        LEFT JOIN dbo.ReceivingOrders po ON po.Id = p.PurchaseOrderId
        WHERE p.MaterialId = m.Id AND p.WarehouseId = @WarehouseId AND p.Status = N'Expected'
          /* Kiện không gắn đơn nào thì vẫn tính; gắn đơn đã hủy hoặc đã đóng
             thì hàng ấy sẽ không bao giờ về. */
          AND (po.Id IS NULL OR po.Status NOT IN (N'Cancelled', N'Completed'))
    ) expPkg
    WHERE m.IsActive = 1
      AND m.MinStockLevel IS NOT NULL
      AND m.MinStockLevel > 0
      AND ISNULL(b.OnHandQuantity, 0) < m.MinStockLevel
    ORDER BY (m.MinStockLevel - ISNULL(b.OnHandQuantity, 0)) DESC, m.MaterialCode;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_AddReceivedQuantity
    @DetailId INT,
    @Quantity DECIMAL(18,4)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.ReceivingOrderLines
    SET    ReceivedQuantity = ReceivedQuantity + @Quantity,
           UpdatedAt        = SYSUTCDATETIME()
    WHERE  Id = @DetailId
      AND  ReceivedQuantity + @Quantity <= OrderedQuantity;

    SELECT @@ROWCOUNT;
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

    UPDATE dbo.ReceivingOrders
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

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetActiveScanForPackage
    @PackageId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.Id, s.PurchaseOrderId, s.PurchaseOrderDetailId, s.ScanId, s.ScanType,
           s.PackageId, s.MaterialId, s.Quantity, s.GoodsReceiptId,
           s.ScannedByUserId, s.DeviceId, s.ClientScannedAt,
           s.VoidedAt, s.VoidedByUserId, s.VoidReason, s.Note, s.CreatedAt,
           p.PackageNumber, m.MaterialCode,
           u.UserName AS ScannedByUserName, u.FullName AS ScannedByFullName
    FROM dbo.ReceivingScans s
    JOIN dbo.MaterialReplicas m     ON m.Id = s.MaterialId
    JOIN dbo.UserReplicas u         ON u.Id = s.ScannedByUserId
    LEFT JOIN dbo.Packages p ON p.Id = s.PackageId
    WHERE s.PackageId = @PackageId AND s.VoidedAt IS NULL;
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
           po.Status, po.TotalAmount, po.Notes, po.CancelReason,
           po.CreatedByUserId, po.SubmittedAt, po.SentAt, po.CompletedAt,
           po.CreatedAt, po.UpdatedAt, po.RowVersion,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           b.Code AS BinCode,
           u.UserName AS CreatedByUserName, u.FullName AS CreatedByFullName
    FROM dbo.ReceivingOrders po
    JOIN dbo.WarehouseReplicas w        ON w.Id = po.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = po.BinId
    JOIN dbo.UserReplicas u             ON u.Id = po.CreatedByUserId
    WHERE po.Id = @Id;

    SELECT d.Id, d.PurchaseOrderId, d.LineNumber, d.MaterialId,
           d.OrderedQuantity, d.ReceivedQuantity, d.UnitPrice, d.LineAmount,
           d.PackingRequired, d.MasterMaterialSize, d.Note, d.CreatedAt, d.UpdatedAt,
           d.ShortageReasonId,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode
    FROM dbo.ReceivingOrderLines d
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
    SELECT @Id = Id FROM dbo.ReceivingOrders WHERE PONumber = @PONumber;

    EXEC dbo.usp_Purchasing_GetById @Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetDetailForUpdate
    @DetailId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT d.Id, d.PurchaseOrderId, d.LineNumber, d.MaterialId,
           d.OrderedQuantity, d.ReceivedQuantity, d.UnitPrice, d.LineAmount,
           d.PackingRequired, d.MasterMaterialSize, d.Note, d.CreatedAt, d.UpdatedAt,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode
    FROM dbo.ReceivingOrderLines d WITH (UPDLOCK, ROWLOCK)
    JOIN dbo.MaterialReplicas m        ON m.Id   = d.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    WHERE d.Id = @DetailId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetForUpdate
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT po.Id, po.PONumber, po.SupplierId, po.SupplierName, po.SupplierCode, po.SupplierEmail,
           po.WarehouseId, po.BinId, po.OrderDate, po.ExpectedDate,
           po.Status, po.TotalAmount, po.Notes, po.CancelReason,
           po.CreatedByUserId, po.SubmittedAt, po.SentAt, po.CompletedAt,
           po.CreatedAt, po.UpdatedAt, po.RowVersion,
           w.Code AS WarehouseCode, w.Name AS WarehouseName,
           b.Code AS BinCode,
           u.UserName AS CreatedByUserName, u.FullName AS CreatedByFullName
    FROM dbo.ReceivingOrders po WITH (UPDLOCK, ROWLOCK)
    JOIN dbo.WarehouseReplicas w        ON w.Id = po.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = po.BinId
    JOIN dbo.UserReplicas u             ON u.Id = po.CreatedByUserId
    WHERE po.Id = @Id;

    SELECT d.Id, d.PurchaseOrderId, d.LineNumber, d.MaterialId,
           d.OrderedQuantity, d.ReceivedQuantity, d.UnitPrice, d.LineAmount,
           d.PackingRequired, d.MasterMaterialSize, d.Note, d.CreatedAt, d.UpdatedAt,
           d.ShortageReasonId,
           m.MaterialCode, m.MaterialName, uom.Code AS UomCode
    FROM dbo.ReceivingOrderLines d
    JOIN dbo.MaterialReplicas m        ON m.Id   = d.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    WHERE d.PurchaseOrderId = @Id
    ORDER BY d.LineNumber;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetPackagesByOrder
    @PurchaseOrderId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT p.Id, p.PackageNumber, p.MaterialId, p.WarehouseId, p.BinId, p.LotId,
           p.Quantity, p.Status, p.PurchaseOrderId, p.ReceivedAt, p.IssuedAt,
           p.CreatedAt, p.UpdatedAt,
           m.MaterialCode, m.MaterialName, w.Code AS WarehouseCode,
           b.Code AS BinCode, l.LotNumber
    FROM dbo.Packages p
    JOIN dbo.MaterialReplicas m         ON m.Id = p.MaterialId
    JOIN dbo.WarehouseReplicas w        ON w.Id = p.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = p.BinId
    LEFT JOIN dbo.InventoryLots l ON l.Id = p.LotId
    WHERE p.PurchaseOrderId = @PurchaseOrderId
    ORDER BY p.PackageNumber;
END
GO

/* Gom Receipts + ReceiptDetails vào 1 round-trip (bỏ N+1 foreach). */
CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetReceiptsByOrder
    @PurchaseOrderId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT r.Id, r.ReceiptNumber, r.PurchaseOrderId, r.WarehouseId, r.BinId,
           r.ReceivedByUserId, r.ReceivedAt, r.ReceiptDate,
           r.TotalQuantity, r.TotalAmount, r.Notes, r.DeviceId, r.CreatedAt,
           po.PONumber,
           u.UserName AS ReceivedByUserName, u.FullName AS ReceivedByFullName
    FROM dbo.GoodsReceipts r
    JOIN dbo.ReceivingOrders po ON po.Id = r.PurchaseOrderId
    JOIN dbo.UserReplicas u           ON u.Id  = r.ReceivedByUserId
    WHERE r.PurchaseOrderId = @PurchaseOrderId
    ORDER BY r.ReceivedAt DESC, r.Id DESC;

    SELECT d.Id, d.GoodsReceiptId, d.PurchaseOrderDetailId, d.MaterialId, d.LotId,
           d.Quantity, d.UnitCost, d.LineAmount, d.CreatedAt,
           m.MaterialCode, m.MaterialName, l.LotNumber
    FROM dbo.GoodsReceiptDetails d
    JOIN dbo.GoodsReceipts r  ON r.Id = d.GoodsReceiptId
    JOIN dbo.MaterialReplicas m      ON m.Id = d.MaterialId
    JOIN dbo.InventoryLots l  ON l.Id = d.LotId
    WHERE r.PurchaseOrderId = @PurchaseOrderId
    ORDER BY d.GoodsReceiptId, d.Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetReceivingBoardData
    @PurchaseOrderId INT
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Tổng hợp từng dòng PO (PendingQuantity + số kiện Expected chưa quét)
    --    kèm lý do thiếu đã chọn cho dòng đó (file 52).
    SELECT
        d.Id AS PurchaseOrderDetailId,
        ISNULL((
            SELECT SUM(s.Quantity)
            FROM dbo.ReceivingScans s
            WHERE s.PurchaseOrderId       = @PurchaseOrderId
              AND s.PurchaseOrderDetailId = d.Id
              AND s.VoidedAt IS NULL
              AND s.GoodsReceiptId IS NULL
        ), 0) AS PendingQuantity,
        (
            SELECT COUNT(1)
            FROM dbo.Packages p
            WHERE p.PurchaseOrderId = @PurchaseOrderId
              AND p.MaterialId      = d.MaterialId
              AND p.Status          = N'Expected'
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.ReceivingScans s
                  WHERE s.PurchaseOrderId = @PurchaseOrderId
                    AND s.PackageId       = p.Id
                    AND s.VoidedAt IS NULL
                    AND s.GoodsReceiptId IS NULL
              )
        ) AS ExpectedPackagesRemaining,
        d.ShortageReasonId,
        sr.Code   AS ShortageReasonCode,
        sr.NameEn AS ShortageReasonName,
        sr.NameVi AS ShortageReasonNameVi
    FROM dbo.ReceivingOrderLines d
    LEFT JOIN dbo.ShortageReasonReplicas sr ON sr.Id = d.ShortageReasonId
    WHERE d.PurchaseOrderId = @PurchaseOrderId
    ORDER BY d.LineNumber;

    -- 2. Các lần quét đang chờ chốt (chưa gắn GoodsReceiptId)
    SELECT s.Id, s.PurchaseOrderId, s.PurchaseOrderDetailId, s.ScanId, s.ScanType,
           s.PackageId, s.MaterialId, s.Quantity, s.GoodsReceiptId,
           s.ScannedByUserId, s.DeviceId, s.ClientScannedAt,
           s.VoidedAt, s.VoidedByUserId, s.VoidReason, s.Note, s.CreatedAt,
           p.PackageNumber, m.MaterialCode,
           u.UserName AS ScannedByUserName, u.FullName AS ScannedByFullName
    FROM dbo.ReceivingScans s
    JOIN dbo.MaterialReplicas m     ON m.Id = s.MaterialId
    JOIN dbo.UserReplicas u         ON u.Id = s.ScannedByUserId
    LEFT JOIN dbo.Packages p ON p.Id = s.PackageId
    WHERE s.PurchaseOrderId = @PurchaseOrderId
      AND s.VoidedAt IS NULL
      AND s.GoodsReceiptId IS NULL
    ORDER BY s.Id;

    -- 3. Các phiếu nhận đã chốt của PO
    SELECT r.Id, r.ReceiptNumber, r.PurchaseOrderId, r.WarehouseId, r.BinId,
           r.ReceivedByUserId, r.ReceivedAt, r.ReceiptDate,
           r.TotalQuantity, r.TotalAmount, r.Notes, r.DeviceId, r.CreatedAt,
           po.PONumber,
           u.UserName AS ReceivedByUserName, u.FullName AS ReceivedByFullName
    FROM dbo.GoodsReceipts r
    JOIN dbo.ReceivingOrders po ON po.Id = r.PurchaseOrderId
    JOIN dbo.UserReplicas u           ON u.Id  = r.ReceivedByUserId
    WHERE r.PurchaseOrderId = @PurchaseOrderId
    ORDER BY r.ReceivedAt DESC, r.Id DESC;
    -- 4. Chi tiết phiếu nhận
    SELECT d.Id, d.GoodsReceiptId, d.PurchaseOrderDetailId, d.MaterialId, d.LotId,
           d.Quantity, d.UnitCost, d.LineAmount, d.CreatedAt,
           m.MaterialCode, m.MaterialName, l.LotNumber
    FROM dbo.GoodsReceiptDetails d
    JOIN dbo.GoodsReceipts r  ON r.Id = d.GoodsReceiptId
    JOIN dbo.MaterialReplicas m      ON m.Id = d.MaterialId
    JOIN dbo.InventoryLots l  ON l.Id = d.LotId
    WHERE r.PurchaseOrderId = @PurchaseOrderId
    ORDER BY d.GoodsReceiptId, d.Id;
END
GO

/* ======================================================== RECEIVING SCANS == */

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetScanByScanId
    @ScanId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.Id, s.PurchaseOrderId, s.PurchaseOrderDetailId, s.ScanId, s.ScanType,
           s.PackageId, s.MaterialId, s.Quantity, s.GoodsReceiptId,
           s.ScannedByUserId, s.DeviceId, s.ClientScannedAt,
           s.VoidedAt, s.VoidedByUserId, s.VoidReason, s.Note, s.CreatedAt,
           p.PackageNumber, m.MaterialCode,
           u.UserName AS ScannedByUserName, u.FullName AS ScannedByFullName
    FROM dbo.ReceivingScans s
    JOIN dbo.MaterialReplicas m     ON m.Id = s.MaterialId
    JOIN dbo.UserReplicas u         ON u.Id = s.ScannedByUserId
    LEFT JOIN dbo.Packages p ON p.Id = s.PackageId
    WHERE s.ScanId = @ScanId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_GetScans
    @PurchaseOrderId INT,
    @IncludeVoided   BIT = 0,
    @PendingOnly     BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.Id, s.PurchaseOrderId, s.PurchaseOrderDetailId, s.ScanId, s.ScanType,
           s.PackageId, s.MaterialId, s.Quantity, s.GoodsReceiptId,
           s.ScannedByUserId, s.DeviceId, s.ClientScannedAt,
           s.VoidedAt, s.VoidedByUserId, s.VoidReason, s.Note, s.CreatedAt,
           p.PackageNumber, m.MaterialCode,
           u.UserName AS ScannedByUserName, u.FullName AS ScannedByFullName
    FROM dbo.ReceivingScans s
    JOIN dbo.MaterialReplicas m     ON m.Id = s.MaterialId
    JOIN dbo.UserReplicas u         ON u.Id = s.ScannedByUserId
    LEFT JOIN dbo.Packages p ON p.Id = s.PackageId
    WHERE s.PurchaseOrderId = @PurchaseOrderId
      AND (@IncludeVoided = 1 OR s.VoidedAt IS NULL)
      AND (@PendingOnly   = 0 OR s.GoodsReceiptId IS NULL)
    ORDER BY s.Id;
END
GO

/* ============================================================ PO PACKAGES == */

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_InsertPackage
    @PackageNumber   NVARCHAR(48),
    @MaterialId      INT,
    @WarehouseId     INT,
    @BinId           INT           = NULL,
    @Quantity        DECIMAL(18,4),
    @Status          NVARCHAR(16),
    @PurchaseOrderId INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.Packages
        (PackageNumber, MaterialId, WarehouseId, BinId, Quantity, Status, PurchaseOrderId)
    OUTPUT INSERTED.Id
    VALUES
        (@PackageNumber, @MaterialId, @WarehouseId, @BinId, @Quantity, @Status, @PurchaseOrderId);
END
GO

/* ========================================================= GOODS RECEIPTS == */

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_InsertReceipt
    @ReceiptNumber    NVARCHAR(32),
    @PurchaseOrderId  INT,
    @WarehouseId      INT,
    @BinId            INT            = NULL,
    @ReceivedByUserId INT,
    @ReceivedAt       DATETIME2(3),
    @ReceiptDate      DATE,
    @TotalQuantity    DECIMAL(18,4),
    @TotalAmount      DECIMAL(18,2),
    @Notes            NVARCHAR(1000) = NULL,
    @DeviceId         NVARCHAR(64)   = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.GoodsReceipts
        (ReceiptNumber, PurchaseOrderId, WarehouseId, BinId, ReceivedByUserId,
         ReceivedAt, ReceiptDate, TotalQuantity, TotalAmount, Notes, DeviceId)
    OUTPUT INSERTED.Id
    VALUES
        (@ReceiptNumber, @PurchaseOrderId, @WarehouseId, @BinId, @ReceivedByUserId,
         @ReceivedAt, @ReceiptDate, @TotalQuantity, @TotalAmount, @Notes, @DeviceId);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_InsertReceiptDetail
    @GoodsReceiptId        INT,
    @PurchaseOrderDetailId INT,
    @MaterialId            INT,
    @LotId                 INT,
    @Quantity              DECIMAL(18,4),
    @UnitCost              DECIMAL(18,2),
    @LineAmount            DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.GoodsReceiptDetails
        (GoodsReceiptId, PurchaseOrderDetailId, MaterialId, LotId,
         Quantity, UnitCost, LineAmount)
    OUTPUT INSERTED.Id
    VALUES
        (@GoodsReceiptId, @PurchaseOrderDetailId, @MaterialId, @LotId,
         @Quantity, @UnitCost, @LineAmount);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_InsertScan
    @PurchaseOrderId       INT,
    @PurchaseOrderDetailId INT,
    @ScanId                UNIQUEIDENTIFIER,
    @ScanType              NVARCHAR(16),
    @PackageId             INT           = NULL,
    @MaterialId            INT,
    @Quantity              DECIMAL(18,4),
    @ScannedByUserId       INT,
    @DeviceId              NVARCHAR(64)  = NULL,
    @ClientScannedAt       DATETIME2(3)  = NULL,
    @Note                  NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.ReceivingScans
        (PurchaseOrderId, PurchaseOrderDetailId, ScanId, ScanType, PackageId,
         MaterialId, Quantity, ScannedByUserId, DeviceId, ClientScannedAt, Note)
    OUTPUT INSERTED.Id
    VALUES
        (@PurchaseOrderId, @PurchaseOrderDetailId, @ScanId, @ScanType, @PackageId,
         @MaterialId, @Quantity, @ScannedByUserId, @DeviceId, @ClientScannedAt, @Note);
END
GO

/* =============================================================================
   59_post_scans_by_id.sql
   B9: chốt phiếu nhận chỉ được đóng dấu đúng những lần quét nó đã cộng.

   Luồng cũ: đọc danh sách lần quét đang chờ -> cộng tồn theo danh sách ấy ->
   UPDATE "mọi lần quét đang chờ của đơn này". Câu cuối không còn nhìn vào danh
   sách đã đọc, nên một lần quét lọt vào giữa hai bước được đóng dấu đã chốt mà
   số lượng của nó chưa bao giờ vào kho. Hàng nằm trong kho, giấy tờ nói đã
   nhận, tồn kho không có — và lần quét ấy không bao giờ chốt lại được nữa.

   Khóa UPDLOCK trên đơn (ReceivingService dùng GetForUpdateAsync ở cả luồng
   quét lẫn luồng chốt) đã đóng khe hở ấy. Danh sách Id ở đây là chốt chặn thứ
   hai: kể cả có lọt, nó cũng chỉ đóng dấu đúng phần đã cộng, và số dòng đổi
   khác số Id thì người gọi biết ngay.
   ============================================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_PostScans
    @PurchaseOrderId INT,
    @GoodsReceiptId  INT,
    @ScanIds         dbo.IntIdList READONLY
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE s
    SET    s.GoodsReceiptId = @GoodsReceiptId
    FROM   dbo.ReceivingScans s
    JOIN   @ScanIds ids ON ids.Id = s.Id
    WHERE  s.PurchaseOrderId = @PurchaseOrderId
      AND  s.GoodsReceiptId IS NULL
      AND  s.VoidedAt IS NULL;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_ReceivePackage
    @PackageId  INT,
    @LotId      INT,
    @BinId      INT          = NULL,
    @ReceivedAt DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Packages
    SET    LotId      = @LotId,
           BinId      = COALESCE(@BinId, BinId),
           Status     = N'Available',
           ReceivedAt = @ReceivedAt,
           UpdatedAt  = SYSUTCDATETIME()
    WHERE  Id = @PackageId AND Status = N'Expected';

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_UpdateReceiptTotals
    @ReceiptId     INT,
    @TotalQuantity DECIMAL(18,4),
    @TotalAmount   DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.GoodsReceipts
    SET    TotalQuantity = @TotalQuantity,
           TotalAmount   = @TotalAmount
    WHERE  Id = @ReceiptId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Purchasing_VoidScan
    @ScanId         INT,
    @VoidedByUserId INT,
    @Reason         NVARCHAR(500),
    @VoidedAt       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.ReceivingScans
    SET    VoidedAt       = @VoidedAt,
           VoidedByUserId = @VoidedByUserId,
           VoidReason     = @Reason
    WHERE  Id = @ScanId AND VoidedAt IS NULL AND GoodsReceiptId IS NULL;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_ReceivingDiscrepancies_GetBySource
    @SourceType NVARCHAR(24),
    @SourceId   INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT d.Id, d.SourceType, d.SourceId, d.SourceNumber, d.SourceDetailId,
           d.MaterialId, m.MaterialCode, m.MaterialName, uom.Code AS UomCode,
           d.WarehouseId, w.Code AS WarehouseCode,
           d.PackageId, p.PackageNumber,
           d.ExpectedQuantity, d.AcceptedQuantity, d.RejectedQuantity, d.DamagedQuantity,
           d.Reason, d.RecordedByUserId, u.FullName AS RecordedByFullName,
           d.DeviceId, d.CreatedAt
    FROM dbo.ReceivingDiscrepancies d
    JOIN dbo.MaterialReplicas      m   ON m.Id   = d.MaterialId
    JOIN dbo.UnitReplicas uom ON uom.Id = m.UomId
    JOIN dbo.WarehouseReplicas     w   ON w.Id   = d.WarehouseId
    JOIN dbo.UserReplicas          u   ON u.Id   = d.RecordedByUserId
    LEFT JOIN dbo.Packages  p   ON p.Id   = d.PackageId
    WHERE d.SourceType = @SourceType AND d.SourceId = @SourceId
    ORDER BY d.Id DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_ReceivingDiscrepancies_Insert
    @SourceType       NVARCHAR(24),
    @SourceId         INT,
    @SourceNumber     NVARCHAR(32),
    @SourceDetailId   INT            = NULL,
    @MaterialId       INT,
    @WarehouseId      INT,
    @PackageId        INT            = NULL,
    @ExpectedQuantity DECIMAL(18,4),
    @AcceptedQuantity DECIMAL(18,4),
    @RejectedQuantity DECIMAL(18,4),
    @DamagedQuantity  DECIMAL(18,4),
    @Reason           NVARCHAR(500),
    @RecordedByUserId INT,
    @DeviceId         NVARCHAR(64)   = NULL,
    @CreatedAt        DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_disc_ins;

        INSERT INTO dbo.ReceivingDiscrepancies
            (SourceType, SourceId, SourceNumber, SourceDetailId, MaterialId, WarehouseId, PackageId,
             ExpectedQuantity, AcceptedQuantity, RejectedQuantity, DamagedQuantity,
             Reason, RecordedByUserId, DeviceId, CreatedAt)
        VALUES
            (@SourceType, @SourceId, @SourceNumber, @SourceDetailId, @MaterialId, @WarehouseId, @PackageId,
             @ExpectedQuantity, @AcceptedQuantity, @RejectedQuantity, @DamagedQuantity,
             @Reason, @RecordedByUserId, @DeviceId, @CreatedAt);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_disc_ins;
        THROW;
    END CATCH
END
GO

/* =============================================================================
   35_sp_goods_receipts.sql
   Stored Procedures cho Quản lý Danh sách Nhận hàng (Header & Details)
   và Danh sách PO đang chờ nhận hàng tại cổng kho.
   Idempotent.
   ============================================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_Receiving_GetPendingOrders
    @WarehouseId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT po.Id             AS PurchaseOrderId,
           po.PONumber,
           po.SupplierName,
           po.SupplierCode,
           po.WarehouseId,
           w.Code            AS WarehouseCode,
           w.Name            AS WarehouseName,
           po.OrderDate,
           po.ExpectedDate,
           po.Status,
           po.TotalAmount,
           ISNULL(agg.OrderedQty, 0)  AS OrderedQuantity,
           ISNULL(agg.ReceivedQty, 0) AS ReceivedQuantity,
           ISNULL(agg.LineCount, 0)   AS LineCount,
           (SELECT COUNT(1) FROM dbo.Packages p
            WHERE p.PurchaseOrderId = po.Id AND p.Status = N'Expected') AS ExpectedPackageCount
    FROM dbo.ReceivingOrders po
    JOIN dbo.WarehouseReplicas w ON w.Id = po.WarehouseId
    OUTER APPLY
    (
        SELECT SUM(d.OrderedQuantity)  AS OrderedQty,
               SUM(d.ReceivedQuantity) AS ReceivedQty,
               COUNT(1)                AS LineCount
        FROM dbo.ReceivingOrderLines d
        WHERE d.PurchaseOrderId = po.Id
    ) agg
    WHERE po.Status IN (N'Sent', N'PartiallyReceived')
      AND (@WarehouseId IS NULL OR po.WarehouseId = @WarehouseId)
    ORDER BY ISNULL(po.ExpectedDate, po.OrderDate) ASC, po.Id DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Receiving_GetReceiptById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Header
    SELECT gr.Id,
           gr.ReceiptNumber,
           gr.PurchaseOrderId,
           po.PONumber,
           po.SupplierName,
           po.SupplierCode,
           po.SupplierEmail,
           po.OrderDate,
           po.ExpectedDate,
           gr.WarehouseId,
           w.Code        AS WarehouseCode,
           w.Name        AS WarehouseName,
           b.Code        AS BinCode,
           gr.ReceiptDate,
           gr.ReceivedAt,
           u.FullName    AS ReceivedByFullName,
           gr.TotalQuantity,
           gr.TotalAmount,
           gr.Notes
    FROM dbo.GoodsReceipts gr
    JOIN dbo.ReceivingOrders po ON po.Id = gr.PurchaseOrderId
    JOIN dbo.WarehouseReplicas     w  ON w.Id  = gr.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = gr.BinId
    JOIN dbo.UserReplicas          u  ON u.Id  = gr.ReceivedByUserId
    WHERE gr.Id = @Id;

    -- 2. Details
    SELECT d.Id,
           d.PurchaseOrderDetailId,
           d.MaterialId,
           m.MaterialCode,
           m.MaterialName,
           uom.Code         AS UomCode,
           d.LotId,
           l.LotNumber,
           d.Quantity,
           d.UnitCost,
           d.LineAmount,
           pod.OrderedQuantity,
           pod.ReceivedQuantity AS CumulativeReceivedQuantity
    FROM dbo.GoodsReceiptDetails d
    JOIN dbo.ReceivingOrderLines pod ON pod.Id = d.PurchaseOrderDetailId
    JOIN dbo.MaterialReplicas            m   ON m.Id   = d.MaterialId
    JOIN dbo.UnitReplicas       uom ON uom.Id = m.UomId
    JOIN dbo.InventoryLots        l   ON l.Id   = d.LotId
    WHERE d.GoodsReceiptId = @Id
    ORDER BY d.Id ASC;

    -- 3. Scans / Packages đã quét trong lần nhận này
    SELECT s.Id,
           s.ScanType,
           p.PackageNumber,
           m.MaterialCode,
           m.MaterialName,
           s.Quantity,
           u.FullName AS ScannedByFullName,
           s.CreatedAt
    FROM dbo.ReceivingScans s
    JOIN dbo.MaterialReplicas m ON m.Id = s.MaterialId
    JOIN dbo.UserReplicas     u ON u.Id = s.ScannedByUserId
    LEFT JOIN dbo.Packages p ON p.Id = s.PackageId
    WHERE s.GoodsReceiptId = @Id
      AND s.VoidedAt IS NULL
    ORDER BY s.Id ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Receiving_SearchReceipts
    @WarehouseId INT           = NULL,
    @SupplierId  INT           = NULL,
    @FromUtc     DATETIME2(3)  = NULL,
    @ToUtc       DATETIME2(3)  = NULL,
    @Receipt     NVARCHAR(200) = NULL,   -- cột Receipt #
    @PoNumber    NVARCHAR(200) = NULL,   -- cột PO #
    @Supplier    NVARCHAR(200) = NULL,   -- cột Supplier
    @ReceivedBy  NVARCHAR(200) = NULL,   -- cột Received By
    @Offset      INT           = 0,
    @PageSize    INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    /* Mỗi cột một tham số thay cho một ô tìm kiếm gộp: ô gộp OR qua mọi cột
       nên quét toàn bảng, còn các tham số này AND với nhau và chỉ chạm đúng
       cột người dùng đang lọc. */
    DECLARE @ReceiptLike    NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Receipt)),    N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Receipt))    + N'%' END;
    DECLARE @PoLike         NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@PoNumber)),   N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@PoNumber))   + N'%' END;
    DECLARE @SupplierLike   NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Supplier)),   N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Supplier))   + N'%' END;
    DECLARE @ReceivedByLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@ReceivedBy)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@ReceivedBy)) + N'%' END;

    -- 1. KPI Summary
    SELECT COUNT(1)                      AS ReceiptCount,
           ISNULL(SUM(gr.TotalQuantity), 0) AS TotalQuantity,
           ISNULL(SUM(gr.TotalAmount), 0)   AS TotalAmount,
           (SELECT COUNT(1) FROM dbo.ReceivingOrders po2
            WHERE po2.Status IN (N'Sent', N'PartiallyReceived')
              AND (@WarehouseId IS NULL OR po2.WarehouseId = @WarehouseId)) AS PendingPoCount
    FROM dbo.GoodsReceipts gr
    JOIN dbo.ReceivingOrders po ON po.Id = gr.PurchaseOrderId
    JOIN dbo.UserReplicas          u  ON u.Id  = gr.ReceivedByUserId
    WHERE (@WarehouseId IS NULL OR gr.WarehouseId = @WarehouseId)
      AND (@SupplierId  IS NULL OR po.SupplierId  = @SupplierId)
      AND (@FromUtc     IS NULL OR gr.ReceivedAt  >= @FromUtc)
      AND (@ToUtc       IS NULL OR gr.ReceivedAt  <= @ToUtc)
      AND (@ReceiptLike    IS NULL OR gr.ReceiptNumber LIKE @ReceiptLike)
      AND (@PoLike         IS NULL OR po.PONumber      LIKE @PoLike)
      AND (@SupplierLike   IS NULL OR po.SupplierName  LIKE @SupplierLike)
      AND (@ReceivedByLike IS NULL OR u.FullName       LIKE @ReceivedByLike);

    -- 2. Total count
    SELECT COUNT(1)
    FROM dbo.GoodsReceipts gr
    JOIN dbo.ReceivingOrders po ON po.Id = gr.PurchaseOrderId
    JOIN dbo.UserReplicas          u  ON u.Id  = gr.ReceivedByUserId
    WHERE (@WarehouseId IS NULL OR gr.WarehouseId = @WarehouseId)
      AND (@SupplierId  IS NULL OR po.SupplierId  = @SupplierId)
      AND (@FromUtc     IS NULL OR gr.ReceivedAt  >= @FromUtc)
      AND (@ToUtc       IS NULL OR gr.ReceivedAt  <= @ToUtc)
      AND (@ReceiptLike    IS NULL OR gr.ReceiptNumber LIKE @ReceiptLike)
      AND (@PoLike         IS NULL OR po.PONumber      LIKE @PoLike)
      AND (@SupplierLike   IS NULL OR po.SupplierName  LIKE @SupplierLike)
      AND (@ReceivedByLike IS NULL OR u.FullName       LIKE @ReceivedByLike);

    -- 3. Header rows (phân trang)
    SELECT gr.Id,
           gr.ReceiptNumber,
           gr.PurchaseOrderId,
           po.PONumber,
           po.SupplierName,
           po.SupplierCode,
           gr.WarehouseId,
           w.Code        AS WarehouseCode,
           w.Name        AS WarehouseName,
           b.Code        AS BinCode,
           gr.ReceiptDate,
           gr.ReceivedAt,
           u.FullName    AS ReceivedByFullName,
           gr.TotalQuantity,
           gr.TotalAmount,
           gr.Notes,
           (SELECT COUNT(1) FROM dbo.GoodsReceiptDetails d WHERE d.GoodsReceiptId = gr.Id) AS LineCount,
           (SELECT COUNT(1) FROM dbo.ReceivingScans s
            WHERE s.GoodsReceiptId = gr.Id AND s.VoidedAt IS NULL AND s.ScanType = N'Package') AS PackageCount
    FROM dbo.GoodsReceipts gr
    JOIN dbo.ReceivingOrders po ON po.Id = gr.PurchaseOrderId
    JOIN dbo.WarehouseReplicas     w  ON w.Id  = gr.WarehouseId
    LEFT JOIN dbo.BinReplicas b ON b.Id = gr.BinId
    JOIN dbo.UserReplicas          u  ON u.Id  = gr.ReceivedByUserId
    WHERE (@WarehouseId IS NULL OR gr.WarehouseId = @WarehouseId)
      AND (@SupplierId  IS NULL OR po.SupplierId  = @SupplierId)
      AND (@FromUtc     IS NULL OR gr.ReceivedAt  >= @FromUtc)
      AND (@ToUtc       IS NULL OR gr.ReceivedAt  <= @ToUtc)
      AND (@ReceiptLike    IS NULL OR gr.ReceiptNumber LIKE @ReceiptLike)
      AND (@PoLike         IS NULL OR po.PONumber      LIKE @PoLike)
      AND (@SupplierLike   IS NULL OR po.SupplierName  LIKE @SupplierLike)
      AND (@ReceivedByLike IS NULL OR u.FullName       LIKE @ReceivedByLike)
    ORDER BY gr.ReceivedAt DESC, gr.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

