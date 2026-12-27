/* Bang thuoc so huu cua service nay. Khong co FK sang service khac. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF TYPE_ID('dbo.IntIdList') IS NULL
    CREATE TYPE dbo.IntIdList AS TABLE (Id INT NOT NULL PRIMARY KEY);
GO

IF OBJECT_ID('dbo.CostCenters','U') IS NULL
BEGIN
CREATE TABLE dbo.[CostCenters]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(32) NOT NULL,
    [Name] NVARCHAR(160) NOT NULL,
    [DepartmentId] INT NOT NULL,
    [IsDefault] BIT NOT NULL CONSTRAINT [DF_CostCenters_IsDefault] DEFAULT ((0)),
    [ContactName] NVARCHAR(120) NOT NULL,
    [ContactEmail] NVARCHAR(160) NOT NULL,
    [ContactPhone] NVARCHAR(40) NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_CostCenters_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(0) NOT NULL CONSTRAINT [DF_CostCenters_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_CostCenters] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_CostCenters_Code] UNIQUE NONCLUSTERED ([Code])
);
CREATE INDEX [IX_CostCenters_Department] ON dbo.[CostCenters] ([DepartmentId], [IsActive]);
END
GO

IF OBJECT_ID('dbo.WbsCodes','U') IS NULL
BEGIN
CREATE TABLE dbo.[WbsCodes]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(40) NOT NULL,
    [Name] NVARCHAR(200) NOT NULL,
    [Category] NVARCHAR(16) NOT NULL CONSTRAINT [DF_WbsCodes_Category] DEFAULT (N'OPX'),
    [CostCenterId] INT NOT NULL,
    [DepartmentId] INT NOT NULL,
    [MonthlyBudget] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_WbsCodes_MonthlyBudget] DEFAULT ((0)),
    [ContactName] NVARCHAR(120) NOT NULL,
    [ContactEmail] NVARCHAR(160) NOT NULL,
    [ContactPhone] NVARCHAR(40) NULL,
    [ValidFrom] DATE NOT NULL CONSTRAINT [DF_WbsCodes_ValidFrom] DEFAULT ('2026-01-01'),
    [ValidTo] DATE NOT NULL CONSTRAINT [DF_WbsCodes_ValidTo] DEFAULT ('2026-12-31'),
    [IsActive] BIT NOT NULL CONSTRAINT [DF_WbsCodes_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(0) NOT NULL CONSTRAINT [DF_WbsCodes_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_WbsCodes] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_WbsCodes_Code] UNIQUE NONCLUSTERED ([Code]),
    CONSTRAINT [FK_WbsCodes_CostCenter] FOREIGN KEY ([CostCenterId]) REFERENCES dbo.[CostCenters] ([Id])
);
CREATE INDEX [IX_WbsCodes_DeptCC] ON dbo.[WbsCodes] ([DepartmentId], [CostCenterId], [IsActive]);
END
GO

IF OBJECT_ID('dbo.BudgetPeriods','U') IS NULL
BEGIN
CREATE TABLE dbo.[BudgetPeriods]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(32) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [StartDate] DATE NOT NULL,
    [EndDate] DATE NOT NULL,
    [Status] NVARCHAR(16) NOT NULL CONSTRAINT [DF_BudgetPeriods_Status] DEFAULT (N'Open'),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_BudgetPeriods_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_BudgetPeriods] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_BudgetPeriods_Code] UNIQUE NONCLUSTERED ([Code]),
    CONSTRAINT [CK_BudgetPeriods_Status] CHECK ([Status]=N'Closed' OR [Status]=N'Open'),
    CONSTRAINT [CK_BudgetPeriods_Range] CHECK ([EndDate]>=[StartDate])
);

END
GO

IF OBJECT_ID('dbo.DepartmentBudgets','U') IS NULL
BEGIN
CREATE TABLE dbo.[DepartmentBudgets]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [DepartmentId] INT NOT NULL,
    [BudgetPeriodId] INT NOT NULL,
    [BudgetAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_DepartmentBudgets_Budget] DEFAULT ((0)),
    [AdjustedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_DepartmentBudgets_Adjusted] DEFAULT ((0)),
    [ReservedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_DepartmentBudgets_Reserved] DEFAULT ((0)),
    [UsedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_DepartmentBudgets_Used] DEFAULT ((0)),
    [RefundedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_DepartmentBudgets_Refunded] DEFAULT ((0)),
    [AvailableAmount] AS ((([BudgetAmount]+[AdjustedAmount])-[ReservedAmount])-[UsedAmount]) PERSISTED,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_DepartmentBudgets_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_DepartmentBudgets] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_DepartmentBudgets_Department_Period] UNIQUE NONCLUSTERED ([DepartmentId], [BudgetPeriodId]),
    CONSTRAINT [CK_DepartmentBudgets_Reserved] CHECK ([ReservedAmount]>=(0)),
    CONSTRAINT [CK_DepartmentBudgets_Used] CHECK ([UsedAmount]>=(0)),
    CONSTRAINT [CK_DepartmentBudgets_Refunded] CHECK ([RefundedAmount]>=(0)),
    CONSTRAINT [CK_DepartmentBudgets_NotOverdrawn] CHECK (((([BudgetAmount]+[AdjustedAmount])-[ReservedAmount])-[UsedAmount])>=(0)),
    CONSTRAINT [FK_DepartmentBudgets_Period] FOREIGN KEY ([BudgetPeriodId]) REFERENCES dbo.[BudgetPeriods] ([Id])
);

END
GO

IF OBJECT_ID('dbo.IssueRequests','U') IS NULL
BEGIN
CREATE TABLE dbo.[IssueRequests]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [RequestNumber] NVARCHAR(32) NOT NULL,
    [RequesterUserId] INT NOT NULL,
    [DepartmentId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [BudgetPeriodId] INT NOT NULL,
    [RequestDate] DATETIME2(3) NOT NULL CONSTRAINT [DF_IssueRequests_RequestDate] DEFAULT (sysutcdatetime()),
    [RequiredDate] DATE NULL,
    [Purpose] NVARCHAR(500) NOT NULL,
    [Notes] NVARCHAR(1000) NULL,
    [ApprovalStatus] NVARCHAR(24) NOT NULL CONSTRAINT [DF_IssueRequests_ApprovalStatus] DEFAULT (N'Draft'),
    [FulfillmentStatus] NVARCHAR(24) NOT NULL CONSTRAINT [DF_IssueRequests_FulfillmentStatus] DEFAULT (N'NotStarted'),
    [TotalAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_IssueRequests_TotalAmount] DEFAULT ((0)),
    [BudgetAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_IssueRequests_BudgetAmount] DEFAULT ((0)),
    [IssuedAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_IssueRequests_IssuedAmount] DEFAULT ((0)),
    [SubmittedAt] DATETIME2(3) NULL,
    [CompletedAt] DATETIME2(3) NULL,
    [ClosingReason] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_IssueRequests_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [AssignedLeaderUserId] INT NULL,
    [AssignedGpsUserId] INT NULL,
    [CostCenterId] INT NULL,
    [WbsCodeId] INT NULL,
    CONSTRAINT [PK_IssueRequests] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_IssueRequests_Number] UNIQUE NONCLUSTERED ([RequestNumber]),
    CONSTRAINT [CK_IssueRequests_ApprovalStatus] CHECK ([ApprovalStatus]=N'Cancelled' OR [ApprovalStatus]=N'CancelRequested' OR [ApprovalStatus]=N'GPSRejected' OR [ApprovalStatus]=N'GPSApproved' OR [ApprovalStatus]=N'LeaderRejected' OR [ApprovalStatus]=N'LeaderApproved' OR [ApprovalStatus]=N'Submitted' OR [ApprovalStatus]=N'Draft'),
    CONSTRAINT [CK_IssueRequests_FulfillmentStatus] CHECK ([FulfillmentStatus]=N'Completed' OR [FulfillmentStatus]=N'PartiallyIssued' OR [FulfillmentStatus]=N'Picking' OR [FulfillmentStatus]=N'NotStarted'),
    CONSTRAINT [CK_IssueRequests_Amounts] CHECK ([TotalAmount]>=(0) AND [BudgetAmount]>=(0) AND [IssuedAmount]>=(0)),
    CONSTRAINT [FK_IssueRequests_CostCenter] FOREIGN KEY ([CostCenterId]) REFERENCES dbo.[CostCenters] ([Id]),
    CONSTRAINT [FK_IssueRequests_WbsCode] FOREIGN KEY ([WbsCodeId]) REFERENCES dbo.[WbsCodes] ([Id]),
    CONSTRAINT [FK_IssueRequests_Period] FOREIGN KEY ([BudgetPeriodId]) REFERENCES dbo.[BudgetPeriods] ([Id])
);
CREATE INDEX [IX_IssueRequests_Approval_Created] ON dbo.[IssueRequests] ([ApprovalStatus], [CreatedAt] DESC) INCLUDE ([RequestNumber], [DepartmentId], [RequesterUserId], [TotalAmount]);
CREATE INDEX [IX_IssueRequests_Department_Period] ON dbo.[IssueRequests] ([DepartmentId], [BudgetPeriodId]) INCLUDE ([ApprovalStatus], [BudgetAmount]);
CREATE INDEX [IX_IssueRequests_Requester] ON dbo.[IssueRequests] ([RequesterUserId], [CreatedAt] DESC);
END
GO

IF OBJECT_ID('dbo.IssueRequestDetails','U') IS NULL
BEGIN
CREATE TABLE dbo.[IssueRequestDetails]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [IssueRequestId] INT NOT NULL,
    [LineNumber] INT NOT NULL,
    [MaterialId] INT NOT NULL,
    [WarehouseId] INT NOT NULL,
    [RequestedQuantity] DECIMAL(18,4) NOT NULL,
    [IssuedQuantity] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_IssueRequestDetails_Issued] DEFAULT ((0)),
    [UnitPrice] DECIMAL(18,2) NOT NULL,
    [TotalAmount] DECIMAL(18,2) NOT NULL,
    [RequiredDate] DATE NULL,
    [BudgetRequired] BIT NOT NULL,
    [PackingRequired] BIT NOT NULL,
    [FifoRequired] BIT NOT NULL,
    [MasterMaterialSize] DECIMAL(18,4) NOT NULL,
    [Note] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_IssueRequestDetails_CreatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [ShortageReasonId] INT NULL,
    CONSTRAINT [PK_IssueRequestDetails] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_IssueRequestDetails_Line] UNIQUE NONCLUSTERED ([IssueRequestId], [LineNumber]),
    CONSTRAINT [CK_IssueRequestDetails_Requested] CHECK ([RequestedQuantity]>(0)),
    CONSTRAINT [CK_IssueRequestDetails_Issued] CHECK ([IssuedQuantity]>=(0)),
    CONSTRAINT [CK_IssueRequestDetails_NotOverIssued] CHECK ([IssuedQuantity]<=[RequestedQuantity]),
    CONSTRAINT [CK_IssueRequestDetails_UnitPrice] CHECK ([UnitPrice]>=(0)),
    CONSTRAINT [FK_IssueRequestDetails_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[IssueRequests] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_IssueRequestDetails_Material] ON dbo.[IssueRequestDetails] ([MaterialId], [WarehouseId]) INCLUDE ([IssueRequestId], [RequestedQuantity], [IssuedQuantity]);
END
GO

IF OBJECT_ID('dbo.IssueApprovals','U') IS NULL
BEGIN
CREATE TABLE dbo.[IssueApprovals]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [IssueRequestId] INT NOT NULL,
    [ApprovalLevel] NVARCHAR(16) NOT NULL,
    [ApproverUserId] INT NOT NULL,
    [ApproverUserName] NVARCHAR(64) NOT NULL,
    [Decision] NVARCHAR(16) NOT NULL,
    [Comment] NVARCHAR(500) NULL,
    [DeviceId] NVARCHAR(128) NULL,
    [IPAddress] NVARCHAR(64) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_IssueApprovals_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_IssueApprovals] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_IssueApprovals_Level] CHECK ([ApprovalLevel]=N'GPS' OR [ApprovalLevel]=N'Leader'),
    CONSTRAINT [CK_IssueApprovals_Decision] CHECK ([Decision]=N'Rejected' OR [Decision]=N'Approved'),
    CONSTRAINT [FK_IssueApprovals_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[IssueRequests] ([Id])
);
CREATE INDEX [IX_IssueApprovals_Request] ON dbo.[IssueApprovals] ([IssueRequestId], [CreatedAt]);
END
GO

IF OBJECT_ID('dbo.IssueApprovalRules','U') IS NULL
BEGIN
CREATE TABLE dbo.[IssueApprovalRules]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [RuleName] NVARCHAR(150) NOT NULL,
    [DepartmentId] INT NULL,
    [RequesterUserId] INT NULL,
    [RequesterJobTitle] NVARCHAR(100) NULL,
    [LeaderApproverUserId] INT NOT NULL,
    [LeaderEmail] NVARCHAR(256) NULL,
    [LeaderPhone] NVARCHAR(32) NULL,
    [BackupLeaderUserId] INT NULL,
    [BackupLeaderEmail] NVARCHAR(256) NULL,
    [BackupLeaderPhone] NVARCHAR(32) NULL,
    [GpsApproverUserId] INT NULL,
    [GpsEmail] NVARCHAR(256) NULL,
    [GpsPhone] NVARCHAR(32) NULL,
    [CcEmails] NVARCHAR(500) NULL,
    [Priority] INT NOT NULL CONSTRAINT [DF_IssueAppRules_Prio] DEFAULT ((100)),
    [IsActive] BIT NOT NULL CONSTRAINT [DF_IssueAppRules_Active] DEFAULT ((1)),
    [Note] NVARCHAR(500) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_IssueAppRules_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedBy] INT NULL,
    [UpdatedAt] DATETIME2(3) NULL,
    [UpdatedBy] INT NULL,
    CONSTRAINT [PK_IssueApprovalRules] PRIMARY KEY CLUSTERED ([Id])
);
CREATE INDEX [IX_IssueApprovalRules_Lookup] ON dbo.[IssueApprovalRules] ([IsActive], [RequesterUserId], [DepartmentId], [Priority]);
END
GO

IF OBJECT_ID('dbo.BudgetTransactions','U') IS NULL
BEGIN
CREATE TABLE dbo.[BudgetTransactions]
(
    [Id] BIGINT IDENTITY(1,1) NOT NULL,
    [DepartmentBudgetId] INT NOT NULL,
    [TransactionType] NVARCHAR(16) NOT NULL,
    [Amount] DECIMAL(18,2) NOT NULL,
    [IssueRequestId] INT NULL,
    [ReferenceNo] NVARCHAR(64) NULL,
    [Reason] NVARCHAR(500) NULL,
    [BalanceAfter] DECIMAL(18,2) NOT NULL,
    [CreatedByUserId] INT NULL,
    [CreatedByUserName] NVARCHAR(64) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_BudgetTransactions_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_BudgetTransactions] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_BudgetTransactions_Type] CHECK ([TransactionType]=N'Adjustment' OR [TransactionType]=N'Refund' OR [TransactionType]=N'Consume' OR [TransactionType]=N'Reserve'),
    CONSTRAINT [CK_BudgetTransactions_Amount] CHECK ([TransactionType]=N'Adjustment' OR [Amount]>(0)),
    CONSTRAINT [FK_BudgetTransactions_Budget] FOREIGN KEY ([DepartmentBudgetId]) REFERENCES dbo.[DepartmentBudgets] ([Id]),
    CONSTRAINT [FK_BudgetTransactions_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[IssueRequests] ([Id])
);
CREATE UNIQUE INDEX [UX_BudgetTransactions_Request_Type] ON dbo.[BudgetTransactions] ([IssueRequestId], [TransactionType]) WHERE ([IssueRequestId] IS NOT NULL);
CREATE INDEX [IX_BudgetTransactions_Budget_CreatedAt] ON dbo.[BudgetTransactions] ([DepartmentBudgetId], [CreatedAt] DESC) INCLUDE ([TransactionType], [Amount], [BalanceAfter]);
END
GO

IF OBJECT_ID('dbo.BudgetTopUpRequests','U') IS NULL
BEGIN
CREATE TABLE dbo.[BudgetTopUpRequests]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [YearMonth] CHAR(7) NOT NULL,
    [DepartmentId] INT NOT NULL,
    [CostCenterId] INT NULL,
    [WbsCodeId] INT NULL,
    [RequestedAmount] DECIMAL(18,2) NOT NULL,
    [Reason] NVARCHAR(500) NOT NULL,
    [ContactName] NVARCHAR(120) NOT NULL,
    [ContactEmail] NVARCHAR(160) NOT NULL,
    [RequestedByUserId] INT NOT NULL,
    [Status] NVARCHAR(24) NOT NULL CONSTRAINT [DF_BudgetTopUp_Status] DEFAULT (N'Sent'),
    [CreatedAt] DATETIME2(0) NOT NULL CONSTRAINT [DF_BudgetTopUp_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_BudgetTopUpRequests] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_BudgetTopUp_CostCenter] FOREIGN KEY ([CostCenterId]) REFERENCES dbo.[CostCenters] ([Id]),
    CONSTRAINT [FK_BudgetTopUp_WbsCode] FOREIGN KEY ([WbsCodeId]) REFERENCES dbo.[WbsCodes] ([Id])
);
CREATE INDEX [IX_BudgetTopUp_MonthWbs] ON dbo.[BudgetTopUpRequests] ([YearMonth], [WbsCodeId]);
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

/* Rieng ban microservice: phien ban tien do nhan tu Warehouse va ly do kho tu choi huy. */
IF COL_LENGTH('dbo.IssueRequests','WarehouseVersion') IS NULL
    ALTER TABLE dbo.IssueRequests ADD
        WarehouseVersion      BIGINT        NOT NULL CONSTRAINT DF_IssueRequests_WarehouseVersion DEFAULT (0),
        CancelReason          NVARCHAR(500) NULL,
        CancelRejectedBecause NVARCHAR(500) NULL;
GO

