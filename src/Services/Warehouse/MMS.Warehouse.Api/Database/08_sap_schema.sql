/* Doi chieu SAP va dong ky. Nam cung Warehouse vi dong ky phai chung transaction voi so kho. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF TYPE_ID('dbo.SapImportDetailList') IS NULL
CREATE TYPE dbo.SapImportDetailList AS TABLE
(
    [RowNumber] INT NOT NULL,
    [MaterialCode] NVARCHAR(32) NULL,
    [MaterialId] INT NULL,
    [WarehouseCode] NVARCHAR(16) NULL,
    [WarehouseId] INT NULL,
    [QuantityIn] DECIMAL(18,4) NULL,
    [QuantityOut] DECIMAL(18,4) NULL,
    [Amount] DECIMAL(18,2) NULL,
    [AveragePrice] DECIMAL(18,2) NULL,
    [IsValid] BIT NOT NULL,
    [ErrorMessage] NVARCHAR(500) NULL,
    [RawLine] NVARCHAR(1000) NULL
);
GO

IF TYPE_ID('dbo.ReconciliationResultList') IS NULL
CREATE TYPE dbo.ReconciliationResultList AS TABLE
(
    [SapImportBatchId] INT NOT NULL,
    [RunNumber] INT NOT NULL,
    [MaterialId] INT NOT NULL,
    [MmsQuantityIn] DECIMAL(18,4) NOT NULL,
    [MmsQuantityOut] DECIMAL(18,4) NOT NULL,
    [MmsAmount] DECIMAL(18,2) NOT NULL,
    [MmsAveragePrice] DECIMAL(18,2) NULL,
    [SapQuantityIn] DECIMAL(18,4) NOT NULL,
    [SapQuantityOut] DECIMAL(18,4) NOT NULL,
    [SapAmount] DECIMAL(18,2) NOT NULL,
    [SapAveragePrice] DECIMAL(18,2) NULL,
    [QuantityDifference] DECIMAL(18,4) NOT NULL,
    [AmountDifference] DECIMAL(18,2) NOT NULL,
    [PriceDifference] DECIMAL(18,2) NULL,
    [ResultType] NVARCHAR(24) NOT NULL,
    [WithinTolerance] BIT NOT NULL,
    [IsResolved] BIT NOT NULL,
    [CreatedAt] DATETIME2(3) NOT NULL
);
GO

IF OBJECT_ID('dbo.FiscalPeriodHistories','U') IS NULL
BEGIN
CREATE TABLE dbo.[FiscalPeriodHistories]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [FiscalPeriodId] INT NOT NULL,
    [Action] NVARCHAR(16) NOT NULL,
    [Reason] NVARCHAR(500) NULL,
    [PerformedByUserId] INT NOT NULL,
    [PerformedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_FiscalHist_At] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_FiscalPeriodHistories] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_FiscalHist_Action] CHECK ([Action]=N'Reopened' OR [Action]=N'Closed' OR [Action]=N'Opened'),
    CONSTRAINT [FK_FiscalHist_Period] FOREIGN KEY ([FiscalPeriodId]) REFERENCES dbo.[FiscalPeriods] ([Id])
);
CREATE INDEX [IX_FiscalPeriodHistories_Period] ON dbo.[FiscalPeriodHistories] ([FiscalPeriodId], [PerformedAt] DESC);
END
GO

IF OBJECT_ID('dbo.SAPImportBatches','U') IS NULL
BEGIN
CREATE TABLE dbo.[SAPImportBatches]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [BatchNumber] NVARCHAR(32) NOT NULL,
    [FiscalPeriodId] INT NOT NULL,
    [FileName] NVARCHAR(260) NOT NULL,
    [FileFormat] NVARCHAR(8) NOT NULL,
    [FileSizeBytes] INT NOT NULL,
    [Status] NVARCHAR(16) NOT NULL CONSTRAINT [DF_SAPImportBatches_Status] DEFAULT (N'Validated'),
    [TotalRows] INT NOT NULL CONSTRAINT [DF_SAPImportBatches_Total] DEFAULT ((0)),
    [ValidRows] INT NOT NULL CONSTRAINT [DF_SAPImportBatches_Valid] DEFAULT ((0)),
    [ErrorRows] INT NOT NULL CONSTRAINT [DF_SAPImportBatches_Error] DEFAULT ((0)),
    [LastRunNumber] INT NOT NULL CONSTRAINT [DF_SAPImportBatches_Run] DEFAULT ((0)),
    [ImportedByUserId] INT NOT NULL,
    [ImportedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_SAPImportBatches_ImportedAt] DEFAULT (sysutcdatetime()),
    [Notes] NVARCHAR(500) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_SAPImportBatches] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_SAPImportBatches_Number] UNIQUE NONCLUSTERED ([BatchNumber]),
    CONSTRAINT [CK_SAPImportBatches_Status] CHECK ([Status]=N'Reconciled' OR [Status]=N'Validated' OR [Status]=N'Rejected'),
    CONSTRAINT [CK_SAPImportBatches_Format] CHECK ([FileFormat]=N'Txt' OR [FileFormat]=N'Csv' OR [FileFormat]=N'Xlsx'),
    CONSTRAINT [CK_SAPImportBatches_Rows] CHECK (([ValidRows]+[ErrorRows])=[TotalRows]),
    CONSTRAINT [FK_SAPImportBatches_Period] FOREIGN KEY ([FiscalPeriodId]) REFERENCES dbo.[FiscalPeriods] ([Id])
);
CREATE INDEX [IX_SAPImportBatches_Period] ON dbo.[SAPImportBatches] ([FiscalPeriodId], [ImportedAt] DESC);
END
GO

IF OBJECT_ID('dbo.SAPImportDetails','U') IS NULL
BEGIN
CREATE TABLE dbo.[SAPImportDetails]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [SAPImportBatchId] INT NOT NULL,
    [RowNumber] INT NOT NULL,
    [MaterialCode] NVARCHAR(32) NULL,
    [MaterialId] INT NULL,
    [WarehouseCode] NVARCHAR(16) NULL,
    [WarehouseId] INT NULL,
    [QuantityIn] DECIMAL(18,4) NULL,
    [QuantityOut] DECIMAL(18,4) NULL,
    [Amount] DECIMAL(18,2) NULL,
    [AveragePrice] DECIMAL(18,2) NULL,
    [IsValid] BIT NOT NULL CONSTRAINT [DF_SAPImportDetails_Valid] DEFAULT ((1)),
    [ErrorMessage] NVARCHAR(500) NULL,
    [RawLine] NVARCHAR(1000) NULL,
    CONSTRAINT [PK_SAPImportDetails] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_SAPImportDetails_Row] UNIQUE NONCLUSTERED ([SAPImportBatchId], [RowNumber]),
    CONSTRAINT [CK_SAPImportDetails_Valid] CHECK ([IsValid]=(1) AND [MaterialId] IS NOT NULL OR [IsValid]=(0) AND [ErrorMessage] IS NOT NULL),
    CONSTRAINT [FK_SAPImportDetails_Batch] FOREIGN KEY ([SAPImportBatchId]) REFERENCES dbo.[SAPImportBatches] ([Id])
);

END
GO

IF OBJECT_ID('dbo.ReconciliationResults','U') IS NULL
BEGIN
CREATE TABLE dbo.[ReconciliationResults]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [SAPImportBatchId] INT NOT NULL,
    [RunNumber] INT NOT NULL,
    [MaterialId] INT NOT NULL,
    [MmsQuantityIn] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RR_MmsIn] DEFAULT ((0)),
    [MmsQuantityOut] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RR_MmsOut] DEFAULT ((0)),
    [MmsAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_RR_MmsAmt] DEFAULT ((0)),
    [MmsAveragePrice] DECIMAL(18,2) NULL,
    [SapQuantityIn] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RR_SapIn] DEFAULT ((0)),
    [SapQuantityOut] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RR_SapOut] DEFAULT ((0)),
    [SapAmount] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_RR_SapAmt] DEFAULT ((0)),
    [SapAveragePrice] DECIMAL(18,2) NULL,
    [QuantityDifference] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_RR_QtyDiff] DEFAULT ((0)),
    [AmountDifference] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_RR_AmtDiff] DEFAULT ((0)),
    [PriceDifference] DECIMAL(18,2) NULL,
    [ResultType] NVARCHAR(24) NOT NULL,
    [WithinTolerance] BIT NOT NULL CONSTRAINT [DF_RR_Tolerance] DEFAULT ((0)),
    [IsResolved] BIT NOT NULL CONSTRAINT [DF_RR_Resolved] DEFAULT ((0)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_RR_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_ReconciliationResults] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_ReconciliationResults_Row] UNIQUE NONCLUSTERED ([SAPImportBatchId], [RunNumber], [MaterialId]),
    CONSTRAINT [CK_RR_Type] CHECK ([ResultType]=N'MissingInMms' OR [ResultType]=N'MissingInSap' OR [ResultType]=N'BudgetDifference' OR [ResultType]=N'PriceDifference' OR [ResultType]=N'QuantityMismatch' OR [ResultType]=N'Matched'),
    CONSTRAINT [FK_RR_Batch] FOREIGN KEY ([SAPImportBatchId]) REFERENCES dbo.[SAPImportBatches] ([Id])
);
CREATE INDEX [IX_RR_BatchRun] ON dbo.[ReconciliationResults] ([SAPImportBatchId], [RunNumber], [ResultType]);
END
GO

IF OBJECT_ID('dbo.AccountingAdjustments','U') IS NULL
BEGIN
CREATE TABLE dbo.[AccountingAdjustments]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [AdjustmentNumber] NVARCHAR(32) NOT NULL,
    [SAPImportBatchId] INT NOT NULL,
    [ReconciliationResultId] INT NULL,
    [MaterialId] INT NOT NULL,
    [DepartmentId] INT NULL,
    [AdjustmentType] NVARCHAR(24) NOT NULL,
    [Amount] DECIMAL(18,2) NULL,
    [Reason] NVARCHAR(500) NOT NULL,
    [BudgetTransactionId] BIGINT NULL,
    [CreatedByUserId] INT NOT NULL,
    [CreatedByUserName] NVARCHAR(64) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_AA_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_AccountingAdjustments] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_AccountingAdjustments_Number] UNIQUE NONCLUSTERED ([AdjustmentNumber]),
    CONSTRAINT [CK_AA_Type] CHECK ([AdjustmentType]=N'QuantityNote' OR [AdjustmentType]=N'PriceCorrection' OR [AdjustmentType]=N'BudgetTopUp'),
    CONSTRAINT [CK_AA_BudgetTopUp] CHECK ([AdjustmentType]<>N'BudgetTopUp' OR [DepartmentId] IS NOT NULL AND [Amount] IS NOT NULL),
    CONSTRAINT [FK_AA_Batch] FOREIGN KEY ([SAPImportBatchId]) REFERENCES dbo.[SAPImportBatches] ([Id]),
    CONSTRAINT [FK_AA_Result] FOREIGN KEY ([ReconciliationResultId]) REFERENCES dbo.[ReconciliationResults] ([Id])
);
CREATE INDEX [IX_AA_Batch] ON dbo.[AccountingAdjustments] ([SAPImportBatchId], [CreatedAt] DESC);
CREATE INDEX [IX_AA_Material] ON dbo.[AccountingAdjustments] ([SAPImportBatchId], [MaterialId]);
END
GO

/* Ly do Requisition khong ghi duoc khoan bo sung ngan sach. */
IF COL_LENGTH('dbo.AccountingAdjustments','FailedReason') IS NULL
    ALTER TABLE dbo.AccountingAdjustments ADD FailedReason NVARCHAR(500) NULL;
GO

