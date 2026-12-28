/* Phiếu nhập sinh từ kế hoạch tháng giữ chỗ trên dòng kế hoạch, như PO.

   Trước đây chỉ PO được ghi lại, nên bấm "Create Inbound Orders" lần nữa lại
   sinh thêm một bộ phiếu cho đúng số hàng ấy. */
IF OBJECT_ID('dbo.InboundRequestPlanLinks','U') IS NULL
BEGIN
CREATE TABLE dbo.[InboundRequestPlanLinks]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PlanItemId] INT NOT NULL,
    [InboundRequestDetailId] INT NOT NULL,
    [Quantity] DECIMAL(18,4) NOT NULL,
    [HeldQuantity] DECIMAL(18,4) NOT NULL, -- phần đang chiếm của kế hoạch; hủy phiếu thì chỉ còn số đã nhận
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_InbPlanLinks_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_InboundRequestPlanLinks] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_InbPlanLinks_PlanItem] FOREIGN KEY ([PlanItemId]) REFERENCES dbo.[MonthlyPurchasePlanItems] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_InbPlanLinks_Detail] FOREIGN KEY ([InboundRequestDetailId]) REFERENCES dbo.[InboundRequestDetails] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_InbPlanLinks_PlanItem] ON dbo.[InboundRequestPlanLinks] ([PlanItemId]);
CREATE INDEX [IX_InbPlanLinks_Detail] ON dbo.[InboundRequestPlanLinks] ([InboundRequestDetailId]);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_AddInboundLink
    @PlanItemId             INT,
    @InboundRequestDetailId INT,
    @Quantity               DECIMAL(18,4)
AS
BEGIN
    SET NOCOUNT ON;

    /* Trần nằm trong chính câu UPDATE nên hai người bấm cùng lúc chỉ một người cộng được. */
    UPDATE dbo.MonthlyPurchasePlanItems
    SET    OrderedQuantity = OrderedQuantity + @Quantity
    WHERE  Id = @PlanItemId
      AND  OrderedQuantity + @Quantity <= PlannedQuantity;

    IF @@ROWCOUNT = 0
    BEGIN
        SELECT 0;
        RETURN;
    END

    INSERT INTO dbo.InboundRequestPlanLinks (PlanItemId, InboundRequestDetailId, Quantity, HeldQuantity)
    VALUES (@PlanItemId, @InboundRequestDetailId, @Quantity, @Quantity);

    SELECT 1;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_GetInboundLinks
    @InboundRequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT l.PlanItemId, d.MaterialId, l.Quantity
    FROM   dbo.InboundRequestPlanLinks l
    JOIN   dbo.InboundRequestDetails d ON d.Id = l.InboundRequestDetailId
    WHERE  d.InboundRequestId = @InboundRequestId
    ORDER BY l.PlanItemId;
END
GO

/* Bỏ hẳn liên kết, dùng trước khi sửa phiếu nháp vì sửa là xóa rồi ghi lại mọi dòng. */
CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_RemoveInboundLinks
    @InboundRequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE pi
    SET    pi.OrderedQuantity = CASE WHEN pi.OrderedQuantity < agg.Qty THEN 0 ELSE pi.OrderedQuantity - agg.Qty END
    FROM   dbo.MonthlyPurchasePlanItems pi
    JOIN  (
             SELECT l.PlanItemId, SUM(l.HeldQuantity) AS Qty
             FROM   dbo.InboundRequestPlanLinks l
             JOIN   dbo.InboundRequestDetails d ON d.Id = l.InboundRequestDetailId
             WHERE  d.InboundRequestId = @InboundRequestId
             GROUP BY l.PlanItemId
          ) agg ON agg.PlanItemId = pi.Id;

    DELETE l
    FROM   dbo.InboundRequestPlanLinks l
    JOIN   dbo.InboundRequestDetails d ON d.Id = l.InboundRequestDetailId
    WHERE  d.InboundRequestId = @InboundRequestId;

    SELECT @@ROWCOUNT;
END
GO

/* Phiếu đã hủy chỉ giữ phần hàng đã nhận, còn lại trả về kế hoạch.

   Tính lại từ trạng thái hiện có chứ không cộng trừ theo sự kiện: tin "đã hủy"
   và tin "đã nhận" của kho có thể đến ngược thứ tự, chạy lại vẫn ra một kết quả. */
CREATE OR ALTER PROCEDURE dbo.usp_PoMonth_SyncInboundLinks
    @InboundRequestId INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Changed TABLE (PlanItemId INT, Delta DECIMAL(18,4));

    UPDATE l
    SET    l.HeldQuantity = x.Held
    OUTPUT inserted.PlanItemId, inserted.HeldQuantity - deleted.HeldQuantity INTO @Changed
    FROM   dbo.InboundRequestPlanLinks l
    JOIN   dbo.InboundRequestDetails d ON d.Id = l.InboundRequestDetailId
    JOIN   dbo.InboundRequests r       ON r.Id = d.InboundRequestId
    CROSS APPLY (SELECT CASE WHEN r.ApprovalStatus = N'Cancelled' AND d.ReceivedQuantity < l.Quantity
                             THEN d.ReceivedQuantity ELSE l.Quantity END AS Held) x
    WHERE  r.Id = @InboundRequestId AND l.HeldQuantity <> x.Held;

    UPDATE pi
    SET    pi.OrderedQuantity = CASE WHEN pi.OrderedQuantity + c.Delta < 0 THEN 0 ELSE pi.OrderedQuantity + c.Delta END
    FROM   dbo.MonthlyPurchasePlanItems pi
    JOIN  (SELECT PlanItemId, SUM(Delta) AS Delta FROM @Changed GROUP BY PlanItemId) c ON c.PlanItemId = pi.Id;

    SELECT COUNT(1) FROM @Changed;
END
GO
