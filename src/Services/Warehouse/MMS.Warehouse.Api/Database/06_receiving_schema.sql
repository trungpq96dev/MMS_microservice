/* Nhan hang. ReceivingOrders va InboundOrders la ban chup chung tu da gui NCC; kho so huu so da nhan. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.SupplierReplicas','U') IS NULL
CREATE TABLE dbo.SupplierReplicas
(
    Id INT NOT NULL CONSTRAINT PK_SupplierReplicas PRIMARY KEY,
    Code NVARCHAR(64) NOT NULL,
    Name NVARCHAR(200) NOT NULL,
    ContactName NVARCHAR(200) NULL,
    Email NVARCHAR(256) NULL,
    Phone NVARCHAR(64) NULL,
    Address NVARCHAR(500) NULL,
    IsActive BIT NOT NULL,
    Version BIGINT NOT NULL
);
GO

IF OBJECT_ID('dbo.CategoryReplicas','U') IS NULL
CREATE TABLE dbo.CategoryReplicas
(
    Id INT NOT NULL CONSTRAINT PK_CategoryReplicas PRIMARY KEY,
    Code NVARCHAR(64) NOT NULL,
    Name NVARCHAR(200) NOT NULL,
    IsActive BIT NOT NULL,
    Version BIGINT NOT NULL
);
GO

IF OBJECT_ID('dbo.ReceivingOrders','U') IS NULL
BEGIN
CREATE TABLE dbo.[ReceivingOrders]
(
    [Id] INT NOT NULL,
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
    CONSTRAINT [CK_PurchaseOrders_Status] CHECK ([Status]=N'Cancelled' OR [Status]=N'Completed' OR [Status]=N'PartiallyReceived' OR [Status]=N'Sent' OR [Status]=N'Submitted' OR [Status]=N'Draft'),
    CONSTRAINT [CK_PurchaseOrders_Total] CHECK ([TotalAmount]>=(0)),
    CONSTRAINT [CK_PurchaseOrders_Dates] CHECK ([ExpectedDate] IS NULL OR [ExpectedDate]>=[OrderDate])
);
CREATE INDEX [IX_PurchaseOrders_Status] ON dbo.[ReceivingOrders] ([Status], [OrderDate] DESC);
CREATE INDEX [IX_PurchaseOrders_Warehouse] ON dbo.[ReceivingOrders] ([WarehouseId], [Status]);
END
GO

IF OBJECT_ID('dbo.ReceivingOrderLines','U') IS NULL
BEGIN
CREATE TABLE dbo.[ReceivingOrderLines]
(
    [Id] INT NOT NULL,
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
    CONSTRAINT [FK_PurchaseOrderDetails_PO] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[ReceivingOrders] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_PurchaseOrderDetails_PO] ON dbo.[ReceivingOrderLines] ([PurchaseOrderId]);
CREATE INDEX [IX_PurchaseOrderDetails_Material] ON dbo.[ReceivingOrderLines] ([MaterialId]);
END
GO

IF OBJECT_ID('dbo.InboundOrders','U') IS NULL
BEGIN
CREATE TABLE dbo.[InboundOrders]
(
    [Id] INT NOT NULL,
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
    CONSTRAINT [CK_InboundRequests_ApprovalStatus] CHECK ([ApprovalStatus]=N'Cancelled' OR [ApprovalStatus]=N'Completed' OR [ApprovalStatus]=N'PartiallyReceived' OR [ApprovalStatus]=N'Sent' OR [ApprovalStatus]=N'Submitted' OR [ApprovalStatus]=N'Draft')
);

END
GO

IF OBJECT_ID('dbo.InboundOrderLines','U') IS NULL
BEGIN
CREATE TABLE dbo.[InboundOrderLines]
(
    [Id] INT NOT NULL,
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
    CONSTRAINT [FK_InboundRequestDetails_Req] FOREIGN KEY ([InboundRequestId]) REFERENCES dbo.[InboundOrders] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_InboundRequestDetails_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])
);
CREATE INDEX [IX_InboundRequestDetails_Req] ON dbo.[InboundOrderLines] ([InboundRequestId]);
END
GO

IF OBJECT_ID('dbo.GoodsReceipts','U') IS NULL
BEGIN
CREATE TABLE dbo.[GoodsReceipts]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [ReceiptNumber] NVARCHAR(32) NOT NULL,
    [PurchaseOrderId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [BinId] INT NULL,
    [ReceivedByUserId] INT NOT NULL,
    [ReceivedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_GoodsReceipts_ReceivedAt] DEFAULT (sysutcdatetime()),
    [ReceiptDate] DATE NOT NULL,
    [TotalQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_GoodsReceipts_TotalQty] DEFAULT ((0)),
    [TotalAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_GoodsReceipts_TotalAmount] DEFAULT ((0)),
    [Notes] NVARCHAR(1000) NULL,
    [DeviceId] NVARCHAR(64) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_GoodsReceipts_CreatedAt] DEFAULT (sysutcdatetime()),
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_GoodsReceipts] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_GoodsReceipts_Number] UNIQUE NONCLUSTERED ([ReceiptNumber]),
    CONSTRAINT [CK_GoodsReceipts_Totals] CHECK ([TotalQuantity]>=(0) AND [TotalAmount]>=(0)),
    CONSTRAINT [FK_GoodsReceipts_PO] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[ReceivingOrders] ([Id])
);
CREATE INDEX [IX_GoodsReceipts_PO] ON dbo.[GoodsReceipts] ([PurchaseOrderId], [ReceivedAt] DESC);
END
GO

IF OBJECT_ID('dbo.GoodsReceiptDetails','U') IS NULL
BEGIN
CREATE TABLE dbo.[GoodsReceiptDetails]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [GoodsReceiptId] INT NOT NULL,
    [PurchaseOrderDetailId] INT NOT NULL,
    [MaterialId] INT NOT NULL,
    [LotId] INT NOT NULL,
    [Quantity] DECIMAL(18,4) NOT NULL,
    [UnitCost] DECIMAL(18,2) NOT NULL,
    [LineAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_GoodsReceiptDetails_Amount] DEFAULT ((0)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_GoodsReceiptDetails_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_GoodsReceiptDetails] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_GoodsReceiptDetails_Line] UNIQUE NONCLUSTERED ([GoodsReceiptId], [PurchaseOrderDetailId]),
    CONSTRAINT [CK_GoodsReceiptDetails_Quantity] CHECK ([Quantity]>(0)),
    CONSTRAINT [CK_GoodsReceiptDetails_UnitCost] CHECK ([UnitCost]>=(0)),
    CONSTRAINT [FK_GoodsReceiptDetails_Receipt] FOREIGN KEY ([GoodsReceiptId]) REFERENCES dbo.[GoodsReceipts] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_GoodsReceiptDetails_PODetail] FOREIGN KEY ([PurchaseOrderDetailId]) REFERENCES dbo.[ReceivingOrderLines] ([Id]),
    CONSTRAINT [FK_GoodsReceiptDetails_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])
);
CREATE INDEX [IX_GoodsReceiptDetails_Receipt] ON dbo.[GoodsReceiptDetails] ([GoodsReceiptId]);
END
GO

IF OBJECT_ID('dbo.ReceivingScans','U') IS NULL
BEGIN
CREATE TABLE dbo.[ReceivingScans]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PurchaseOrderId] INT NOT NULL,
    [PurchaseOrderDetailId] INT NOT NULL,
    [ScanId] UNIQUEIDENTIFIER NOT NULL,
    [ScanType] NVARCHAR(16) NOT NULL,
    [PackageId] INT NULL,
    [MaterialId] INT NOT NULL,
    [Quantity] DECIMAL(18,4) NOT NULL,
    [GoodsReceiptId] INT NULL,
    [ScannedByUserId] INT NOT NULL,
    [DeviceId] NVARCHAR(64) NULL,
    [ClientScannedAt] DATETIME2(3) NULL,
    [VoidedAt] DATETIME2(3) NULL,
    [VoidedByUserId] INT NULL,
    [VoidReason] NVARCHAR(500) NULL,
    [Note] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_ReceivingScans_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_ReceivingScans] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_ReceivingScans_ScanId] UNIQUE NONCLUSTERED ([ScanId]),
    CONSTRAINT [CK_ReceivingScans_Quantity] CHECK ([Quantity]>(0)),
    CONSTRAINT [CK_ReceivingScans_Type] CHECK ([ScanType]=N'Loose' OR [ScanType]=N'Package'),
    CONSTRAINT [CK_ReceivingScans_PackagePair] CHECK ([ScanType]=N'Package' AND [PackageId] IS NOT NULL OR [ScanType]=N'Loose' AND [PackageId] IS NULL),
    CONSTRAINT [CK_ReceivingScans_VoidPair] CHECK ([VoidedAt] IS NULL AND [VoidedByUserId] IS NULL OR [VoidedAt] IS NOT NULL AND [VoidedByUserId] IS NOT NULL),
    CONSTRAINT [FK_ReceivingScans_PO] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[ReceivingOrders] ([Id]),
    CONSTRAINT [FK_ReceivingScans_PODetail] FOREIGN KEY ([PurchaseOrderDetailId]) REFERENCES dbo.[ReceivingOrderLines] ([Id]),
    CONSTRAINT [FK_ReceivingScans_Package] FOREIGN KEY ([PackageId]) REFERENCES dbo.[Packages] ([Id]),
    CONSTRAINT [FK_ReceivingScans_Receipt] FOREIGN KEY ([GoodsReceiptId]) REFERENCES dbo.[GoodsReceipts] ([Id])
);
CREATE INDEX [IX_ReceivingScans_PO] ON dbo.[ReceivingScans] ([PurchaseOrderId], [Id]);
CREATE UNIQUE INDEX [UX_ReceivingScans_Package] ON dbo.[ReceivingScans] ([PackageId]) WHERE ([PackageId] IS NOT NULL AND [VoidedAt] IS NULL);
END
GO

IF OBJECT_ID('dbo.ReceivingDiscrepancies','U') IS NULL
BEGIN
CREATE TABLE dbo.[ReceivingDiscrepancies]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [SourceType] NVARCHAR(24) NOT NULL,
    [SourceId] INT NOT NULL,
    [SourceNumber] NVARCHAR(32) NOT NULL,
    [SourceDetailId] INT NULL,
    [MaterialId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [PackageId] INT NULL,
    [ExpectedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RecvDisc_Expected] DEFAULT ((0)),
    [AcceptedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RecvDisc_Accepted] DEFAULT ((0)),
    [RejectedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RecvDisc_Rejected] DEFAULT ((0)),
    [DamagedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RecvDisc_Damaged] DEFAULT ((0)),
    [Reason] NVARCHAR(500) NOT NULL,
    [RecordedByUserId] INT NOT NULL,
    [DeviceId] NVARCHAR(64) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_RecvDisc_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_ReceivingDiscrepancies] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_RecvDisc_Source] CHECK ([SourceType]=N'StockTransfer' OR [SourceType]=N'InboundRequest' OR [SourceType]=N'PurchaseOrder'),
    CONSTRAINT [CK_RecvDisc_Qty] CHECK ([ExpectedQuantity]>=(0) AND [AcceptedQuantity]>=(0) AND [RejectedQuantity]>=(0) AND [DamagedQuantity]>=(0)),
    CONSTRAINT [FK_RecvDisc_Package] FOREIGN KEY ([PackageId]) REFERENCES dbo.[Packages] ([Id])
);
CREATE INDEX [IX_ReceivingDiscrepancies_Source] ON dbo.[ReceivingDiscrepancies] ([SourceType], [SourceId], [CreatedAt] DESC);
END
GO

/* Lenh huy den truoc chung tu: chung tu den sau se khong duoc mo. */
IF OBJECT_ID('dbo.CancelledReceivings','U') IS NULL
CREATE TABLE dbo.CancelledReceivings
(
    DocumentType NVARCHAR(24) NOT NULL,
    DocumentId   INT          NOT NULL,
    CONSTRAINT PK_CancelledReceivings PRIMARY KEY (DocumentType, DocumentId)
);
GO

