/* Bang thuoc so huu cua service nay. Khong co FK sang service khac. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF TYPE_ID('dbo.IntIdList') IS NULL
    CREATE TYPE dbo.IntIdList AS TABLE (Id INT NOT NULL PRIMARY KEY);
GO

/* Ban chup cua phieu da duyet. Id trung Id phieu ben Requisition.
   Requisition so huu duyet va ngan sach; bang nay so huu tien do lay hang. */
IF OBJECT_ID('dbo.PickOrders','U') IS NULL
CREATE TABLE dbo.PickOrders
(
    Id                   INT            NOT NULL CONSTRAINT PK_PickOrders PRIMARY KEY,
    RequestNumber        NVARCHAR(32)   NOT NULL CONSTRAINT UQ_PickOrders_Number UNIQUE,
    RequesterUserId      INT            NOT NULL,
    DepartmentId         INT            NOT NULL,
    WarehouseId          INT            NOT NULL,
    AssignedLeaderUserId INT            NULL,
    BackupLeaderUserId   INT            NULL,
    AssignedGpsUserId    INT            NULL,
    RequestDate          DATETIME2(3)   NOT NULL,
    RequiredDate         DATE           NULL,
    Purpose              NVARCHAR(500)  NOT NULL,
    Notes                NVARCHAR(1000) NULL,
    ApprovalStatus       NVARCHAR(24)   NOT NULL CONSTRAINT CK_PickOrders_Approval CHECK (ApprovalStatus IN (N'GPSApproved', N'Cancelled')),
    FulfillmentStatus    NVARCHAR(24)   NOT NULL CONSTRAINT DF_PickOrders_Fulfillment DEFAULT (N'NotStarted')
        CONSTRAINT CK_PickOrders_Fulfillment CHECK (FulfillmentStatus IN (N'NotStarted', N'Picking', N'PartiallyIssued', N'Completed')),
    TotalAmount          DECIMAL(18,2)  NOT NULL,
    BudgetAmount         DECIMAL(18,2)  NOT NULL,
    IssuedAmount         DECIMAL(18,2)  NOT NULL CONSTRAINT DF_PickOrders_Issued DEFAULT (0),
    ApprovedAt           DATETIME2(3)   NOT NULL,
    CompletedAt          DATETIME2(3)   NULL,
    ClosingReason        NVARCHAR(500)  NULL,
    CreatedAt            DATETIME2(3)   NOT NULL CONSTRAINT DF_PickOrders_Created DEFAULT (SYSUTCDATETIME()),
    UpdatedAt            DATETIME2(3)   NULL
);
GO

IF OBJECT_ID('dbo.PickOrderLines','U') IS NULL
BEGIN
CREATE TABLE dbo.PickOrderLines
(
    Id                 INT           NOT NULL CONSTRAINT PK_PickOrderLines PRIMARY KEY,
    IssueRequestId     INT           NOT NULL CONSTRAINT FK_PickOrderLines_Order REFERENCES dbo.PickOrders (Id),
    LineNumber         INT           NOT NULL,
    MaterialId         INT           NOT NULL,
    WarehouseId        INT           NOT NULL,
    RequestedQuantity  DECIMAL(18,4) NOT NULL,
    IssuedQuantity     DECIMAL(18,4) NOT NULL CONSTRAINT DF_PickOrderLines_Issued DEFAULT (0),
    UnitPrice          DECIMAL(18,2) NOT NULL,
    TotalAmount        DECIMAL(18,2) NOT NULL,
    RequiredDate       DATE          NULL,
    BudgetRequired     BIT           NOT NULL,
    PackingRequired    BIT           NOT NULL,
    FifoRequired       BIT           NOT NULL,
    MasterMaterialSize DECIMAL(18,4) NOT NULL,
    Note               NVARCHAR(500) NULL,
    ShortageReasonId   INT           NULL,
    CreatedAt          DATETIME2(3)  NOT NULL CONSTRAINT DF_PickOrderLines_Created DEFAULT (SYSUTCDATETIME()),
    UpdatedAt          DATETIME2(3)  NULL,
    CONSTRAINT CK_PickOrderLines_Issued CHECK (IssuedQuantity >= 0 AND IssuedQuantity <= RequestedQuantity)
);
CREATE INDEX IX_PickOrderLines_Order ON dbo.PickOrderLines (IssueRequestId);
END
GO

/* Lenh huy den truoc lenh duyet: ghi lai de lenh duyet den sau khong mo phieu. */
IF OBJECT_ID('dbo.CancelledRequests','U') IS NULL
CREATE TABLE dbo.CancelledRequests (RequestId INT NOT NULL CONSTRAINT PK_CancelledRequests PRIMARY KEY);
GO

IF OBJECT_ID('dbo.FiscalPeriods','U') IS NULL
BEGIN
CREATE TABLE dbo.[FiscalPeriods]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PeriodCode] CHAR(7) NOT NULL,
    [Year] INT NOT NULL,
    [Month] INT NOT NULL,
    [StartDate] DATE NOT NULL,
    [EndDate] DATE NOT NULL,
    [Status] NVARCHAR(16) NOT NULL CONSTRAINT [DF_FiscalPeriods_Status] DEFAULT (N'Open'),
    [QuantityTolerance] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_FiscalPeriods_QtyTol] DEFAULT ((0)),
    [AmountTolerancePercent] DECIMAL(9,4) NOT NULL CONSTRAINT [DF_FiscalPeriods_AmtPct] DEFAULT ((0.5)),
    [AmountToleranceAbsolute] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_FiscalPeriods_AmtAbs] DEFAULT ((10000)),
    [ClosedAt] DATETIME2(3) NULL,
    [ClosedByUserId] INT NULL,
    [CloseNote] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_FiscalPeriods_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [ReopenedAt] DATETIME2(3) NULL,
    [ReopenedByUserId] INT NULL,
    [ReopenReason] NVARCHAR(500) NULL,
    CONSTRAINT [PK_FiscalPeriods] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_FiscalPeriods_Code] UNIQUE NONCLUSTERED ([PeriodCode]),
    CONSTRAINT [CK_FiscalPeriods_Status] CHECK ([Status]=N'Closed' OR [Status]=N'Open'),
    CONSTRAINT [CK_FiscalPeriods_Month] CHECK ([Month]>=(1) AND [Month]<=(12)),
    CONSTRAINT [CK_FiscalPeriods_Dates] CHECK ([EndDate]>=[StartDate]),
    CONSTRAINT [CK_FiscalPeriods_ClosedBy] CHECK ([Status]=N'Open' OR [ClosedAt] IS NOT NULL AND [ClosedByUserId] IS NOT NULL)
);

END
GO

IF OBJECT_ID('dbo.InventoryBalances','U') IS NULL
BEGIN
CREATE TABLE dbo.[InventoryBalances]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [MaterialId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [OnHandQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InventoryBalances_OnHand] DEFAULT ((0)),
    [ReservedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InventoryBalances_Reserved] DEFAULT ((0)),
    [InTransitQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InventoryBalances_InTransit] DEFAULT ((0)),
    [AvailableQuantity] AS ([OnHandQuantity]-[ReservedQuantity]) PERSISTED,
    [AverageCost] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InventoryBalances_AverageCost] DEFAULT ((0)),
    [LastMovementAt] DATETIME2(3) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_InventoryBalances_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_InventoryBalances] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_InventoryBalances_Material_Warehouse] UNIQUE NONCLUSTERED ([MaterialId], [WarehouseId]),
    CONSTRAINT [CK_InventoryBalances_AverageCost] CHECK ([AverageCost]>=(0)),
    CONSTRAINT [CK_InventoryBalances_OnHand] CHECK ([OnHandQuantity]>=(0)),
    CONSTRAINT [CK_InventoryBalances_Reserved] CHECK ([ReservedQuantity]>=(0)),
    CONSTRAINT [CK_InventoryBalances_InTransit] CHECK ([InTransitQuantity]>=(0)),
    CONSTRAINT [CK_InventoryBalances_NotOverReserved] CHECK ([ReservedQuantity]<=[OnHandQuantity])
);

END
GO

IF OBJECT_ID('dbo.InventoryLots','U') IS NULL
BEGIN
CREATE TABLE dbo.[InventoryLots]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [LotNumber] NVARCHAR(32) NOT NULL,
    [MaterialId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [BinId] INT NULL,
    [ReceiptDate] DATE NOT NULL,
    [UnitCost] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_InventoryLots_UnitCost] DEFAULT ((0)),
    [ReceivedQuantity] DECIMAL(18,4) NOT NULL,
    [OnHandQuantity] DECIMAL(18,4) NOT NULL,
    [ReservedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InventoryLots_Reserved] DEFAULT ((0)),
    [AvailableQuantity] AS ([OnHandQuantity]-[ReservedQuantity]) PERSISTED,
    [Status] NVARCHAR(16) NOT NULL CONSTRAINT [DF_InventoryLots_Status] DEFAULT (N'Active'),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_InventoryLots_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [ExpiryDate] DATE NULL,
    CONSTRAINT [PK_InventoryLots] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_InventoryLots_Number] UNIQUE NONCLUSTERED ([LotNumber], [MaterialId], [WarehouseId]),
    CONSTRAINT [CK_InventoryLots_Received] CHECK ([ReceivedQuantity]>(0)),
    CONSTRAINT [CK_InventoryLots_OnHand] CHECK ([OnHandQuantity]>=(0)),
    CONSTRAINT [CK_InventoryLots_Reserved] CHECK ([ReservedQuantity]>=(0)),
    CONSTRAINT [CK_InventoryLots_NotOverReserved] CHECK ([ReservedQuantity]<=[OnHandQuantity]),
    CONSTRAINT [CK_InventoryLots_UnitCost] CHECK ([UnitCost]>=(0)),
    CONSTRAINT [CK_InventoryLots_Status] CHECK ([Status]=N'Blocked' OR [Status]=N'Depleted' OR [Status]=N'Active')
);
CREATE INDEX [IX_InventoryLots_Fifo] ON dbo.[InventoryLots] ([MaterialId], [WarehouseId], [ReceiptDate], [Id]) INCLUDE ([OnHandQuantity], [ReservedQuantity], [UnitCost], [LotNumber], [BinId]) WHERE ([OnHandQuantity]>(0));
END
GO

IF OBJECT_ID('dbo.InventoryLedger','U') IS NULL
BEGIN
CREATE TABLE dbo.[InventoryLedger]
(
    [Id] BIGINT IDENTITY(1,1) NOT NULL,
    [TransactionType] NVARCHAR(24) NOT NULL,
    [MaterialId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [BinId] INT NULL,
    [LotId] INT NULL,
    [QuantityIn] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InventoryLedger_In] DEFAULT ((0)),
    [QuantityOut] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_InventoryLedger_Out] DEFAULT ((0)),
    [BalanceAfter] DECIMAL(18,4) NOT NULL,
    [UnitCost] DECIMAL(18,2) NULL,
    [ReferenceType] NVARCHAR(32) NOT NULL,
    [ReferenceId] INT NULL,
    [ReferenceNo] NVARCHAR(32) NULL,
    [UserId] INT NULL,
    [UserName] NVARCHAR(64) NULL,
    [Note] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_InventoryLedger_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_InventoryLedger] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_InventoryLedger_Quantities] CHECK ([QuantityIn]>=(0) AND [QuantityOut]>=(0)),
    CONSTRAINT [CK_InventoryLedger_OneSide] CHECK ([QuantityIn]>(0) AND [QuantityOut]=(0) OR [QuantityIn]=(0) AND [QuantityOut]>(0)),
    CONSTRAINT [CK_InventoryLedger_Type] CHECK ([TransactionType]=N'ReturnToVendor' OR [TransactionType]=N'Reversal' OR [TransactionType]=N'Adjustment' OR [TransactionType]=N'TransferIn' OR [TransactionType]=N'TransferOut' OR [TransactionType]=N'GoodsIssue' OR [TransactionType]=N'GoodsReceipt'),
    CONSTRAINT [FK_InventoryLedger_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])
);
CREATE INDEX [IX_InventoryLedger_Material] ON dbo.[InventoryLedger] ([MaterialId], [WarehouseId], [CreatedAt] DESC) INCLUDE ([TransactionType], [QuantityIn], [QuantityOut], [LotId], [ReferenceNo]);
CREATE INDEX [IX_InventoryLedger_Reference] ON dbo.[InventoryLedger] ([ReferenceType], [ReferenceId]) INCLUDE ([MaterialId], [LotId], [QuantityOut], [QuantityIn]);
END
GO

IF OBJECT_ID('dbo.Packages','U') IS NULL
BEGIN
CREATE TABLE dbo.[Packages]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PackageNumber] NVARCHAR(48) NOT NULL,
    [MaterialId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [BinId] INT NULL,
    [LotId] INT NULL,
    [Quantity] DECIMAL(18,4) NOT NULL,
    [Status] NVARCHAR(16) NOT NULL CONSTRAINT [DF_Packages_Status] DEFAULT (N'Available'),
    [PurchaseOrderId] INT NULL,
    [ReceivedAt] DATETIME2(3) NULL,
    [IssuedAt] DATETIME2(3) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_Packages_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [StockTransferId] INT NULL,
    CONSTRAINT [PK_Packages] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Packages_Number] UNIQUE NONCLUSTERED ([PackageNumber]),
    CONSTRAINT [CK_Packages_Quantity_NonNegative] CHECK ([Quantity]>=(0) AND ([Status]<>N'Available' OR [Quantity]>(0))),
    CONSTRAINT [CK_Packages_Status] CHECK ([Status]=N'Returned' OR [Status]=N'Lost' OR [Status]=N'Damaged' OR [Status]=N'InTransit' OR [Status]=N'Issued' OR [Status]=N'Available' OR [Status]=N'Quarantine' OR [Status]=N'Expected'),
    CONSTRAINT [FK_Packages_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])
);
CREATE INDEX [IX_Packages_Material] ON dbo.[Packages] ([MaterialId], [WarehouseId], [Status]) INCLUDE ([PackageNumber], [Quantity], [LotId]);
CREATE INDEX [IX_Packages_PurchaseOrder] ON dbo.[Packages] ([PurchaseOrderId]) INCLUDE ([Status], [Quantity], [MaterialId]) WHERE ([PurchaseOrderId] IS NOT NULL);
CREATE INDEX [IX_Packages_StockTransfer] ON dbo.[Packages] ([StockTransferId]) WHERE ([StockTransferId] IS NOT NULL);
END
GO

IF OBJECT_ID('dbo.PickingSessions','U') IS NULL
BEGIN
CREATE TABLE dbo.[PickingSessions]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [IssueRequestId] INT NOT NULL,
    [ClaimedByUserId] INT NOT NULL,
    [ClaimedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_PickingSessions_ClaimedAt] DEFAULT (sysutcdatetime()),
    [ExpiresAt] DATETIME2(3) NOT NULL,
    [LastScanAt] DATETIME2(3) NULL,
    [ReleasedAt] DATETIME2(3) NULL,
    [ReleasedByUserId] INT NULL,
    [ReleaseType] NVARCHAR(16) NULL,
    [ReleaseReason] NVARCHAR(500) NULL,
    [DeviceId] NVARCHAR(64) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_PickingSessions_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_PickingSessions] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_PickingSessions_Expires] CHECK ([ExpiresAt]>[ClaimedAt]),
    CONSTRAINT [CK_PickingSessions_ReleaseType] CHECK ([ReleaseType] IS NULL OR ([ReleaseType]=N'AutoReleased' OR [ReleaseType]=N'ForceReleased' OR [ReleaseType]=N'Released' OR [ReleaseType]=N'Completed')),
    CONSTRAINT [CK_PickingSessions_ReleasePair] CHECK ([ReleasedAt] IS NULL AND [ReleaseType] IS NULL OR [ReleasedAt] IS NOT NULL AND [ReleaseType] IS NOT NULL),
    CONSTRAINT [FK_PickingSessions_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[PickOrders] ([Id])
);
CREATE UNIQUE INDEX [UX_PickingSessions_ActiveClaim] ON dbo.[PickingSessions] ([IssueRequestId]) WHERE ([ReleasedAt] IS NULL);
CREATE INDEX [IX_PickingSessions_Expiry] ON dbo.[PickingSessions] ([ExpiresAt]) INCLUDE ([IssueRequestId], [ClaimedByUserId]) WHERE ([ReleasedAt] IS NULL);
END
GO

IF OBJECT_ID('dbo.PickingScans','U') IS NULL
BEGIN
CREATE TABLE dbo.[PickingScans]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [PickingSessionId] INT NOT NULL,
    [IssueRequestId] INT NOT NULL,
    [IssueRequestDetailId] INT NOT NULL,
    [ScanId] UNIQUEIDENTIFIER NOT NULL,
    [ScanType] NVARCHAR(16) NOT NULL,
    [PackageId] INT NULL,
    [MaterialId] INT NOT NULL,
    [LotId] INT NULL,
    [Quantity] DECIMAL(18,4) NOT NULL,
    [ScannedByUserId] INT NOT NULL,
    [DeviceId] NVARCHAR(64) NULL,
    [ClientScannedAt] DATETIME2(3) NULL,
    [VoidedAt] DATETIME2(3) NULL,
    [VoidedByUserId] INT NULL,
    [VoidReason] NVARCHAR(500) NULL,
    [Note] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_PickingScans_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_PickingScans] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_PickingScans_ScanId] UNIQUE NONCLUSTERED ([ScanId]),
    CONSTRAINT [CK_PickingScans_Quantity] CHECK ([Quantity]>(0)),
    CONSTRAINT [CK_PickingScans_Type] CHECK ([ScanType]=N'Loose' OR [ScanType]=N'Package'),
    CONSTRAINT [CK_PickingScans_VoidPair] CHECK ([VoidedAt] IS NULL AND [VoidedByUserId] IS NULL OR [VoidedAt] IS NOT NULL AND [VoidedByUserId] IS NOT NULL),
    CONSTRAINT [CK_PickingScans_PackagePair] CHECK ([ScanType]=N'Loose' OR [PackageId] IS NOT NULL),
    CONSTRAINT [FK_PickingScans_Session] FOREIGN KEY ([PickingSessionId]) REFERENCES dbo.[PickingSessions] ([Id]),
    CONSTRAINT [FK_PickingScans_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[PickOrders] ([Id]),
    CONSTRAINT [FK_PickingScans_Detail] FOREIGN KEY ([IssueRequestDetailId]) REFERENCES dbo.[PickOrderLines] ([Id]),
    CONSTRAINT [FK_PickingScans_Package] FOREIGN KEY ([PackageId]) REFERENCES dbo.[Packages] ([Id]),
    CONSTRAINT [FK_PickingScans_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])
);
CREATE UNIQUE INDEX [UX_PickingScans_Package] ON dbo.[PickingScans] ([PackageId]) WHERE ([PackageId] IS NOT NULL AND [VoidedAt] IS NULL AND [ScanType]=N'Package');
CREATE INDEX [IX_PickingScans_Session] ON dbo.[PickingScans] ([PickingSessionId], [CreatedAt]) INCLUDE ([IssueRequestDetailId], [ScanType], [Quantity], [VoidedAt]);
CREATE INDEX [IX_PickingScans_Package_Active] ON dbo.[PickingScans] ([PackageId]) INCLUDE ([ScanType], [Quantity], [IssueRequestId]) WHERE ([PackageId] IS NOT NULL AND [VoidedAt] IS NULL);
END
GO

IF OBJECT_ID('dbo.PickingExceptionLogs','U') IS NULL
BEGIN
CREATE TABLE dbo.[PickingExceptionLogs]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [IssueRequestId] INT NULL,
    [RequestNumber] NVARCHAR(32) NULL,
    [PackageNumber] NVARCHAR(64) NULL,
    [ExceptionType] NVARCHAR(48) NOT NULL,
    [ErrorCode] NVARCHAR(48) NOT NULL,
    [Message] NVARCHAR(500) NOT NULL,
    [UserId] INT NULL,
    [DeviceId] NVARCHAR(64) NULL,
    [IPAddress] NVARCHAR(64) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_PickEx_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_PickingExceptionLogs] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_PickEx_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[PickOrders] ([Id])
);
CREATE INDEX [IX_PickingExceptionLogs_Request] ON dbo.[PickingExceptionLogs] ([IssueRequestId], [CreatedAt] DESC);
END
GO

IF OBJECT_ID('dbo.IssueTransactions','U') IS NULL
BEGIN
CREATE TABLE dbo.[IssueTransactions]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [TransactionNumber] NVARCHAR(32) NOT NULL,
    [IssueRequestId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [IssuedByUserId] INT NOT NULL,
    [TransactionDate] DATETIME2(3) NOT NULL CONSTRAINT [DF_IssueTransactions_Date] DEFAULT (sysutcdatetime()),
    [TotalQuantity] DECIMAL(18,4) NOT NULL,
    [TotalAmount] DECIMAL(18,2) NOT NULL,
    [IsShortClosed] BIT NOT NULL CONSTRAINT [DF_IssueTransactions_ShortClosed] DEFAULT ((0)),
    [ClosingReason] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_IssueTransactions_CreatedAt] DEFAULT (sysutcdatetime()),
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_IssueTransactions] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_IssueTransactions_Request] UNIQUE NONCLUSTERED ([IssueRequestId]),
    CONSTRAINT [UQ_IssueTransactions_Number] UNIQUE NONCLUSTERED ([TransactionNumber]),
    CONSTRAINT [CK_IssueTransactions_Total] CHECK ([TotalQuantity]>=(0) AND [TotalAmount]>=(0)),
    CONSTRAINT [CK_IssueTransactions_ShortReason] CHECK ([IsShortClosed]=(0) OR [ClosingReason] IS NOT NULL AND len(ltrim(rtrim([ClosingReason])))>(0)),
    CONSTRAINT [FK_IssueTransactions_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[PickOrders] ([Id])
);

END
GO

IF OBJECT_ID('dbo.IssueTransactionLines','U') IS NULL
BEGIN
CREATE TABLE dbo.[IssueTransactionLines]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [IssueTransactionId] INT NOT NULL,
    [IssueRequestDetailId] INT NOT NULL,
    [MaterialId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [LotId] INT NOT NULL,
    [BinId] INT NULL,
    [Quantity] DECIMAL(18,4) NOT NULL,
    [UnitCost] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_IssueTransactionLines_UnitCost] DEFAULT ((0)),
    [UnitPrice] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_IssueTransactionLines_UnitPrice] DEFAULT ((0)),
    [Amount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_IssueTransactionLines_Amount] DEFAULT ((0)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_IssueTransactionLines_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_IssueTransactionLines] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_IssueTransactionLines_Quantity] CHECK ([Quantity]>(0)),
    CONSTRAINT [FK_IssueTransactionLines_Transaction] FOREIGN KEY ([IssueTransactionId]) REFERENCES dbo.[IssueTransactions] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_IssueTransactionLines_Detail] FOREIGN KEY ([IssueRequestDetailId]) REFERENCES dbo.[PickOrderLines] ([Id]),
    CONSTRAINT [FK_IssueTransactionLines_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])
);
CREATE INDEX [IX_IssueTransactionLines_Transaction] ON dbo.[IssueTransactionLines] ([IssueTransactionId]) INCLUDE ([IssueRequestDetailId], [LotId], [Quantity], [Amount]);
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

