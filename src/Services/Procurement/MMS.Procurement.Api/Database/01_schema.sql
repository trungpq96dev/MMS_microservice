/* Bang thuoc so huu cua service nay. Khong co FK sang service khac. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF TYPE_ID('dbo.IntIdList') IS NULL
    CREATE TYPE dbo.IntIdList AS TABLE (Id INT NOT NULL PRIMARY KEY);
GO

IF OBJECT_ID('dbo.PurchaseOrders','U') IS NULL
BEGIN
CREATE TABLE dbo.[PurchaseOrders]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PONumber] NVARCHAR(32) NOT NULL,
    [SupplierName] NVARCHAR(200) NOT NULL,
    [SupplierCode] NVARCHAR(32) NULL,
    [WarehouseId] INT NOT NULL,
    [BinId] INT NULL,
    [OrderDate] DATE NOT NULL,
    [ExpectedDate] DATE NULL,
    [Status] NVARCHAR(24) NOT NULL CONSTRAINT [DF_PurchaseOrders_Status] DEFAULT (N'Draft'),
    [TotalAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_PurchaseOrders_TotalAmount] DEFAULT ((0)),
    [Notes] NVARCHAR(1000) NULL,
    [CancelReason] NVARCHAR(500) NULL,
    [CreatedByUserId] INT NOT NULL,
    [SubmittedAt] DATETIME2(3) NULL,
    [SentAt] DATETIME2(3) NULL,
    [CompletedAt] DATETIME2(3) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_PurchaseOrders_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [SupplierId] INT NULL,
    [SupplierEmail] NVARCHAR(200) NULL,
    CONSTRAINT [PK_PurchaseOrders] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_PurchaseOrders_Number] UNIQUE NONCLUSTERED ([PONumber]),
    CONSTRAINT [CK_PurchaseOrders_Status] CHECK ([Status]=N'Cancelled' OR [Status]=N'CancelRequested' OR [Status]=N'Completed' OR [Status]=N'PartiallyReceived' OR [Status]=N'Sent' OR [Status]=N'Submitted' OR [Status]=N'Draft'),
    CONSTRAINT [CK_PurchaseOrders_Total] CHECK ([TotalAmount]>=(0)),
    CONSTRAINT [CK_PurchaseOrders_Dates] CHECK ([ExpectedDate] IS NULL OR [ExpectedDate]>=[OrderDate])
);
CREATE INDEX [IX_PurchaseOrders_Status] ON dbo.[PurchaseOrders] ([Status], [OrderDate] DESC);
CREATE INDEX [IX_PurchaseOrders_Warehouse] ON dbo.[PurchaseOrders] ([WarehouseId], [Status]);
END
GO

IF OBJECT_ID('dbo.PurchaseOrderDetails','U') IS NULL
BEGIN
CREATE TABLE dbo.[PurchaseOrderDetails]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PurchaseOrderId] INT NOT NULL,
    [LineNumber] INT NOT NULL,
    [MaterialId] INT NOT NULL,
    [OrderedQuantity] DECIMAL(18,4) NOT NULL,
    [ReceivedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_PurchaseOrderDetails_Received] DEFAULT ((0)),
    [UnitPrice] DECIMAL(18,2) NOT NULL,
    [LineAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_PurchaseOrderDetails_Amount] DEFAULT ((0)),
    [PackingRequired] BIT NOT NULL CONSTRAINT [DF_PurchaseOrderDetails_Packing] DEFAULT ((0)),
    [MasterMaterialSize] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_PurchaseOrderDetails_Size] DEFAULT ((1)),
    [Note] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_PurchaseOrderDetails_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [ShortageReasonId] INT NULL,
    CONSTRAINT [PK_PurchaseOrderDetails] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_PurchaseOrderDetails_Material] UNIQUE NONCLUSTERED ([PurchaseOrderId], [MaterialId]),
    CONSTRAINT [UQ_PurchaseOrderDetails_Line] UNIQUE NONCLUSTERED ([PurchaseOrderId], [LineNumber]),
    CONSTRAINT [CK_PurchaseOrderDetails_Ordered] CHECK ([OrderedQuantity]>(0)),
    CONSTRAINT [CK_PurchaseOrderDetails_Received] CHECK ([ReceivedQuantity]>=(0)),
    CONSTRAINT [CK_PurchaseOrderDetails_NotOver] CHECK ([ReceivedQuantity]<=[OrderedQuantity]),
    CONSTRAINT [CK_PurchaseOrderDetails_UnitPrice] CHECK ([UnitPrice]>=(0)),
    CONSTRAINT [CK_PurchaseOrderDetails_Size] CHECK ([MasterMaterialSize]>(0)),
    CONSTRAINT [FK_PurchaseOrderDetails_PO] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[PurchaseOrders] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_PurchaseOrderDetails_PO] ON dbo.[PurchaseOrderDetails] ([PurchaseOrderId]);
CREATE INDEX [IX_PurchaseOrderDetails_Material] ON dbo.[PurchaseOrderDetails] ([MaterialId]);
END
GO

IF OBJECT_ID('dbo.InboundRequests','U') IS NULL
BEGIN
CREATE TABLE dbo.[InboundRequests]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [RequestNumber] NVARCHAR(32) NOT NULL,
    [InboundType] NVARCHAR(24) NOT NULL,
    [RequesterUserId] INT NOT NULL,
    [DepartmentId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [BinId] INT NULL,
    [SupplierId] INT NULL,
    [ReferencePoNumber] NVARCHAR(32) NULL,
    [RequestDate] DATETIME2(3) NOT NULL CONSTRAINT [DF_InboundRequests_Date] DEFAULT (sysutcdatetime()),
    [ExpectedDate] DATE NULL,
    [Purpose] NVARCHAR(500) NOT NULL,
    [Notes] NVARCHAR(1000) NULL,
    [ApprovalStatus] NVARCHAR(24) NOT NULL CONSTRAINT [DF_InboundRequests_ApprovalStatus] DEFAULT (N'Draft'),
    [ReceivingStatus] NVARCHAR(24) NOT NULL CONSTRAINT [DF_InboundRequests_ReceivingStatus] DEFAULT (N'NotStarted'),
    [TotalQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InboundRequests_TotalQty] DEFAULT ((0)),
    [TotalAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_InboundRequests_TotalAmt] DEFAULT ((0)),
    [SubmittedAt] DATETIME2(3) NULL,
    [CompletedAt] DATETIME2(3) NULL,
    [ReceivedByUserId] INT NULL,
    [ClosingReason] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_InboundRequests_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [PurchaseOrderId] INT NULL,
    [SentAt] DATETIME2(3) NULL,
    [SentByUserId] INT NULL,
    CONSTRAINT [PK_InboundRequests] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_InboundRequests_Number] UNIQUE NONCLUSTERED ([RequestNumber]),
    CONSTRAINT [CK_InboundRequests_ReceivingStatus] CHECK ([ReceivingStatus]=N'Completed' OR [ReceivingStatus]=N'PartiallyReceived' OR [ReceivingStatus]=N'NotStarted'),
    CONSTRAINT [CK_InboundRequests_Type] CHECK ([InboundType]=N'Other' OR [InboundType]=N'PurchaseOrder' OR [InboundType]=N'EmergencyPurchase' OR [InboundType]=N'Sample' OR [InboundType]=N'ReturnFromProduction'),
    CONSTRAINT [CK_InboundRequests_ApprovalStatus] CHECK ([ApprovalStatus]=N'Cancelled' OR [ApprovalStatus]=N'CancelRequested' OR [ApprovalStatus]=N'Completed' OR [ApprovalStatus]=N'PartiallyReceived' OR [ApprovalStatus]=N'Sent' OR [ApprovalStatus]=N'Submitted' OR [ApprovalStatus]=N'Draft'),
    CONSTRAINT [FK_InboundRequests_PurchaseOrder] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[PurchaseOrders] ([Id])
);

END
GO

IF OBJECT_ID('dbo.InboundRequestDetails','U') IS NULL
BEGIN
CREATE TABLE dbo.[InboundRequestDetails]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [InboundRequestId] INT NOT NULL,
    [LineNumber] INT NOT NULL,
    [MaterialId] INT NOT NULL,
    [RequestedQuantity] DECIMAL(18,4) NOT NULL,
    [ReceivedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InboundRequestDetails_RecQty] DEFAULT ((0)),
    [UnitCost] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_InboundRequestDetails_Cost] DEFAULT ((0)),
    [LineAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_InboundRequestDetails_Amount] DEFAULT ((0)),
    [PackingRequired] BIT NOT NULL CONSTRAINT [DF_InboundRequestDetails_Pack] DEFAULT ((0)),
    [MasterMaterialSize] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InboundRequestDetails_Size] DEFAULT ((1)),
    [LotId] INT NULL,
    [Note] NVARCHAR(500) NULL,
    [RejectedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InboundReqDetails_Rejected] DEFAULT ((0)),
    [DamagedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InboundReqDetails_Damaged] DEFAULT ((0)),
    [WarehouseId] INT NULL,
    [BinId] INT NULL,
    [ShortageReasonId] INT NULL,
    CONSTRAINT [PK_InboundRequestDetails] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_InboundRequestDetails_Qty] CHECK ([RequestedQuantity]>(0)),
    CONSTRAINT [FK_InboundRequestDetails_Req] FOREIGN KEY ([InboundRequestId]) REFERENCES dbo.[InboundRequests] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_InboundRequestDetails_Req] ON dbo.[InboundRequestDetails] ([InboundRequestId]);
END
GO

IF OBJECT_ID('dbo.InboundApprovals','U') IS NULL
BEGIN
CREATE TABLE dbo.[InboundApprovals]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [InboundRequestId] INT NOT NULL,
    [ApprovalLevel] NVARCHAR(16) NOT NULL,
    [ApproverUserId] INT NOT NULL,
    [ApproverUserName] NVARCHAR(64) NOT NULL,
    [Decision] NVARCHAR(16) NOT NULL,
    [Comment] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_InboundApprovals_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_InboundApprovals] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_InboundApprovals_Req] FOREIGN KEY ([InboundRequestId]) REFERENCES dbo.[InboundRequests] ([Id]) ON DELETE CASCADE
);

END
GO

IF OBJECT_ID('dbo.MonthlyPurchasePlans','U') IS NULL
BEGIN
CREATE TABLE dbo.[MonthlyPurchasePlans]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PlanCode] NVARCHAR(32) NOT NULL,
    [PlanYear] INT NOT NULL,
    [PlanMonth] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [Status] NVARCHAR(24) NOT NULL CONSTRAINT [DF_MonthlyPurchasePlans_Status] DEFAULT (N'Draft'),
    [TotalPlannedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_MonthlyPurchasePlans_Total] DEFAULT ((0)),
    [Notes] NVARCHAR(1000) NULL,
    [CreatedByUserId] INT NOT NULL,
    [ApprovedByUserId] INT NULL,
    [ApprovedAt] DATETIME2(3) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_MonthlyPurchasePlans_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    CONSTRAINT [PK_MonthlyPurchasePlans] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_MonthlyPurchasePlans_MonthWh] UNIQUE NONCLUSTERED ([PlanYear], [PlanMonth], [WarehouseId]),
    CONSTRAINT [UQ_MonthlyPurchasePlans_Code] UNIQUE NONCLUSTERED ([PlanCode]),
    CONSTRAINT [CK_MonthlyPurchasePlans_Month] CHECK ([PlanMonth]>=(1) AND [PlanMonth]<=(12)),
    CONSTRAINT [CK_MonthlyPurchasePlans_Status] CHECK ([Status]=N'Closed' OR [Status]=N'Approved' OR [Status]=N'Submitted' OR [Status]=N'Draft')
);

END
GO

IF OBJECT_ID('dbo.MonthlyPurchasePlanItems','U') IS NULL
BEGIN
CREATE TABLE dbo.[MonthlyPurchasePlanItems]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PlanId] INT NOT NULL,
    [SupplierId] INT NULL,
    [MaterialId] INT NOT NULL,
    [CurrentStockSnapshot] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_MonthlyPlanItems_Stock] DEFAULT ((0)),
    [MinStockLevel] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_MonthlyPlanItems_Min] DEFAULT ((0)),
    [AvgMonthlyUsage] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_MonthlyPlanItems_Avg] DEFAULT ((0)),
    [SuggestedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_MonthlyPlanItems_Sug] DEFAULT ((0)),
    [PlannedQuantity] DECIMAL(18,4) NOT NULL,
    [UnitPrice] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_MonthlyPlanItems_Price] DEFAULT ((0)),
    [PlannedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_MonthlyPlanItems_Amt] DEFAULT ((0)),
    [OrderedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_MonthlyPlanItems_Ord] DEFAULT ((0)),
    [Note] NVARCHAR(500) NULL,
    CONSTRAINT [PK_MonthlyPurchasePlanItems] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_MonthlyPlanItems_Mat] UNIQUE NONCLUSTERED ([PlanId], [MaterialId]),
    CONSTRAINT [CK_MonthlyPlanItems_Planned] CHECK ([PlannedQuantity]>=(0)),
    CONSTRAINT [FK_MonthlyPlanItems_Plan] FOREIGN KEY ([PlanId]) REFERENCES dbo.[MonthlyPurchasePlans] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_MonthlyPlanItems_Plan] ON dbo.[MonthlyPurchasePlanItems] ([PlanId]);
END
GO

IF OBJECT_ID('dbo.PurchaseOrderPlanLinks','U') IS NULL
BEGIN
CREATE TABLE dbo.[PurchaseOrderPlanLinks]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PlanItemId] INT NOT NULL,
    [PurchaseOrderDetailId] INT NOT NULL,
    [Quantity] DECIMAL(18,4) NOT NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_PoPlanLinks_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_PurchaseOrderPlanLinks] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_PoPlanLinks_PlanItem] FOREIGN KEY ([PlanItemId]) REFERENCES dbo.[MonthlyPurchasePlanItems] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_PoPlanLinks_PoDetail] FOREIGN KEY ([PurchaseOrderDetailId]) REFERENCES dbo.[PurchaseOrderDetails] ([Id]) ON DELETE CASCADE
);

END
GO

IF OBJECT_ID('dbo.PurchaseRequests','U') IS NULL
BEGIN
CREATE TABLE dbo.[PurchaseRequests]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PRNumber] NVARCHAR(32) NOT NULL,
    [RequesterUserId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [RequiredDate] DATE NULL,
    [Purpose] NVARCHAR(500) NOT NULL,
    [Status] NVARCHAR(24) NOT NULL CONSTRAINT [DF_PurchaseRequests_Status] DEFAULT (N'Draft'),
    [EstimatedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_PurchaseRequests_Amount] DEFAULT ((0)),
    [ApprovedByUserId] INT NULL,
    [ApprovedAt] DATETIME2(3) NULL,
    [RejectionReason] NVARCHAR(500) NULL,
    [ConvertedPurchaseOrderId] INT NULL,
    [Notes] NVARCHAR(1000) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_PurchaseRequests_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    CONSTRAINT [PK_PurchaseRequests] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_PurchaseRequests_Number] UNIQUE NONCLUSTERED ([PRNumber]),
    CONSTRAINT [CK_PurchaseRequests_Status] CHECK ([Status]=N'Cancelled' OR [Status]=N'ConvertedToPO' OR [Status]=N'Rejected' OR [Status]=N'Approved' OR [Status]=N'Submitted' OR [Status]=N'Draft'),
    CONSTRAINT [FK_PurchaseRequests_PO] FOREIGN KEY ([ConvertedPurchaseOrderId]) REFERENCES dbo.[PurchaseOrders] ([Id])
);

END
GO

IF OBJECT_ID('dbo.PurchaseRequestDetails','U') IS NULL
BEGIN
CREATE TABLE dbo.[PurchaseRequestDetails]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PurchaseRequestId] INT NOT NULL,
    [LineNumber] INT NOT NULL,
    [MaterialId] INT NOT NULL,
    [SuggestedSupplierId] INT NULL,
    [RequestedQuantity] DECIMAL(18,4) NOT NULL,
    [EstimatedUnitPrice] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_PurchaseRequestDetails_Price] DEFAULT ((0)),
    [LineAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_PurchaseRequestDetails_Amount] DEFAULT ((0)),
    [Note] NVARCHAR(500) NULL,
    CONSTRAINT [PK_PurchaseRequestDetails] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_PurchaseRequestDetails_Qty] CHECK ([RequestedQuantity]>(0)),
    CONSTRAINT [FK_PurchaseRequestDetails_PR] FOREIGN KEY ([PurchaseRequestId]) REFERENCES dbo.[PurchaseRequests] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_PurchaseRequestDetails_PR] ON dbo.[PurchaseRequestDetails] ([PurchaseRequestId]);
END
GO

IF OBJECT_ID('dbo.DocumentCounters','U') IS NULL
BEGIN
CREATE TABLE dbo.[DocumentCounters]
(
    [Prefix] NVARCHAR(16) NOT NULL,
    [PeriodKey] NVARCHAR(16) NOT NULL,
    [NextValue] INT NOT NULL CONSTRAINT [DF_DocumentCounters_NextValue] DEFAULT ((1)),
    [UpdatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_DocumentCounters_UpdatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_DocumentCounters] PRIMARY KEY CLUSTERED ([Prefix], [PeriodKey]),
    CONSTRAINT [CK_DocumentCounters_NextValue] CHECK ([NextValue]>(0))
);

END
GO

IF OBJECT_ID('dbo.AuditLogs','U') IS NULL
BEGIN
CREATE TABLE dbo.[AuditLogs]
(
    [Id] BIGINT IDENTITY(1,1) NOT NULL,
    [UserId] INT NULL,
    [UserName] NVARCHAR(64) NULL,
    [Action] NVARCHAR(64) NOT NULL,
    [EntityType] NVARCHAR(64) NOT NULL,
    [EntityId] NVARCHAR(64) NULL,
    [OldValue] NVARCHAR(MAX) NULL,
    [NewValue] NVARCHAR(MAX) NULL,
    [DeviceId] NVARCHAR(128) NULL,
    [IPAddress] NVARCHAR(64) NULL,
    [Description] NVARCHAR(500) NULL,
    [CorrelationId] UNIQUEIDENTIFIER NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_AuditLogs_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_AuditLogs] PRIMARY KEY CLUSTERED ([Id])
);
CREATE INDEX [IX_AuditLogs_Entity] ON dbo.[AuditLogs] ([EntityType], [EntityId], [CreatedAt] DESC);
CREATE INDEX [IX_AuditLogs_CreatedAt] ON dbo.[AuditLogs] ([CreatedAt] DESC) INCLUDE ([UserName], [Action], [EntityType], [EntityId]);
CREATE INDEX [IX_AuditLogs_UserId] ON dbo.[AuditLogs] ([UserId], [CreatedAt] DESC);
END
GO

/* Rieng ban microservice: so lieu do Warehouse bao ve va ly do kho tu choi huy. */
IF COL_LENGTH('dbo.PurchaseOrders','WarehouseVersion') IS NULL
    ALTER TABLE dbo.PurchaseOrders ADD
        WarehouseVersion      BIGINT        NOT NULL CONSTRAINT DF_PurchaseOrders_WhVersion DEFAULT (0),
        WarehouseStatus       NVARCHAR(24)  NULL,
        CancelRejectedBecause NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.PurchaseOrderDetails','PackageCount') IS NULL
    ALTER TABLE dbo.PurchaseOrderDetails ADD PackageCount INT NOT NULL CONSTRAINT DF_PurchaseOrderDetails_Packages DEFAULT (0);
IF COL_LENGTH('dbo.InboundRequests','WarehouseVersion') IS NULL
    ALTER TABLE dbo.InboundRequests ADD
        WarehouseVersion      BIGINT        NOT NULL CONSTRAINT DF_InboundRequests_WhVersion DEFAULT (0),
        CancelRejectedBecause NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.InboundRequestDetails','LotNumber') IS NULL
    ALTER TABLE dbo.InboundRequestDetails ADD LotNumber NVARCHAR(64) NULL;
GO

