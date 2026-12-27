/* IQC, put-away, tra NCC, kiem ke. Khong co FK sang bang cua service khac. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.IqcInspections', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.IqcInspections
    (
        Id                INT            IDENTITY(1,1) NOT NULL,
        InspectionNumber  NVARCHAR(32)   NOT NULL,
        InboundRequestId  INT            NULL,
        PurchaseOrderId   INT            NULL,
        MaterialId        INT            NOT NULL,
        LotId             INT            NULL,
        PackageId         INT            NULL,
        WarehouseId       INT            NOT NULL,
        InspectedQty      DECIMAL(18,4)  NOT NULL,
        PassedQty         DECIMAL(18,4)  NOT NULL CONSTRAINT DF_Iqc_PassedQty   DEFAULT (0),
        RejectedQty       DECIMAL(18,4)  NOT NULL CONSTRAINT DF_Iqc_RejectedQty DEFAULT (0),
        ScrapQty          DECIMAL(18,4)  NOT NULL CONSTRAINT DF_Iqc_ScrapQty    DEFAULT (0),
        Status            NVARCHAR(24)   NOT NULL CONSTRAINT DF_Iqc_Status      DEFAULT (N'Pending'),
        DefectReason      NVARCHAR(500)  NULL,
        InspectorUserId   INT            NULL,
        InspectedAt       DATETIME2(3)   NULL,
        Notes             NVARCHAR(1000) NULL,
        CreatedByUserId   INT            NULL,
        CreatedAt         DATETIME2(3)   NOT NULL CONSTRAINT DF_Iqc_CreatedAt   DEFAULT (SYSUTCDATETIME()),
        RowVersion        ROWVERSION     NOT NULL,

        CONSTRAINT PK_IqcInspections PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_IqcInspections_Number UNIQUE (InspectionNumber),
        CONSTRAINT FK_Iqc_Lot       FOREIGN KEY (LotId)            REFERENCES dbo.InventoryLots(Id),
        CONSTRAINT FK_Iqc_Package   FOREIGN KEY (PackageId)        REFERENCES dbo.Packages(Id),
        CONSTRAINT CK_Iqc_Status CHECK (Status IN (N'Pending', N'InProgress', N'Passed', N'PartiallyPassed', N'Failed')),
        CONSTRAINT CK_Iqc_Qty CHECK (InspectedQty > 0 AND PassedQty >= 0 AND RejectedQty >= 0 AND ScrapQty >= 0)
    );

    CREATE INDEX IX_Iqc_Status_Wh ON dbo.IqcInspections (Status, WarehouseId, CreatedAt DESC);
END
GO

IF OBJECT_ID('dbo.PutAwayTasks', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PutAwayTasks
    (
        Id               INT              IDENTITY(1,1) NOT NULL,
        TaskNumber       NVARCHAR(32)     NOT NULL,
        IqcInspectionId  INT              NULL,
        MaterialId       INT              NOT NULL,
        LotId            INT              NULL,
        PackageId        INT              NULL,
        WarehouseId      INT              NOT NULL,
        FromBinId        INT              NULL,
        ToBinId          INT              NULL,
        PlannedQty       DECIMAL(18,4)    NOT NULL,
        MovedQty         DECIMAL(18,4)    NOT NULL CONSTRAINT DF_PutAway_MovedQty DEFAULT (0),
        Status           NVARCHAR(24)     NOT NULL CONSTRAINT DF_PutAway_Status   DEFAULT (N'Pending'),
        AssignedUserId   INT              NULL,
        CompletedById    INT              NULL,
        ScanId           UNIQUEIDENTIFIER NULL,
        Notes            NVARCHAR(500)    NULL,
        CompletedAt      DATETIME2(3)     NULL,
        CreatedAt        DATETIME2(3)     NOT NULL CONSTRAINT DF_PutAway_CreatedAt DEFAULT (SYSUTCDATETIME()),
        RowVersion       ROWVERSION       NOT NULL,

        CONSTRAINT PK_PutAwayTasks PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_PutAwayTasks_Number UNIQUE (TaskNumber),
        CONSTRAINT FK_PutAway_Iqc       FOREIGN KEY (IqcInspectionId) REFERENCES dbo.IqcInspections(Id),
        CONSTRAINT FK_PutAway_Lot       FOREIGN KEY (LotId)           REFERENCES dbo.InventoryLots(Id),
        CONSTRAINT FK_PutAway_Package   FOREIGN KEY (PackageId)       REFERENCES dbo.Packages(Id),
        CONSTRAINT CK_PutAway_Status CHECK (Status IN (N'Pending', N'Completed', N'Cancelled')),
        CONSTRAINT CK_PutAway_Qty CHECK (PlannedQty > 0 AND MovedQty >= 0)
    );

    CREATE INDEX IX_PutAway_Status_Wh ON dbo.PutAwayTasks (Status, WarehouseId, CreatedAt DESC);
    CREATE UNIQUE INDEX UX_PutAway_ScanId ON dbo.PutAwayTasks (ScanId) WHERE ScanId IS NOT NULL;
END
GO

IF OBJECT_ID('dbo.VendorReturns', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.VendorReturns
    (
        Id                     INT            IDENTITY(1,1) NOT NULL,
        ReturnNumber           NVARCHAR(32)   NOT NULL,
        SupplierId             INT            NOT NULL,
        WarehouseId            INT            NOT NULL,
        SourceInboundRequestId INT            NULL,
        SourceIqcId            INT            NULL,
        Status                 NVARCHAR(24)   NOT NULL CONSTRAINT DF_VendorReturns_Status DEFAULT (N'Draft'),
        Reason                 NVARCHAR(500)  NOT NULL,
        TotalQuantity          DECIMAL(18,4)  NOT NULL CONSTRAINT DF_VendorReturns_Qty    DEFAULT (0),
        TotalAmount            DECIMAL(18,2)  NOT NULL CONSTRAINT DF_VendorReturns_Amt    DEFAULT (0),
        Notes                  NVARCHAR(1000) NULL,
        CreatedByUserId        INT            NOT NULL,
        ApprovedByUserId       INT            NULL,
        ApprovedAt             DATETIME2(3)   NULL,
        DispatchedByUserId     INT            NULL,
        DispatchedAt           DATETIME2(3)   NULL,
        CompletedAt            DATETIME2(3)   NULL,
        CreatedAt              DATETIME2(3)   NOT NULL CONSTRAINT DF_VendorReturns_Created DEFAULT (SYSUTCDATETIME()),
        RowVersion             ROWVERSION     NOT NULL,

        CONSTRAINT PK_VendorReturns PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_VendorReturns_Number UNIQUE (ReturnNumber),
        CONSTRAINT FK_RTV_Iqc         FOREIGN KEY (SourceIqcId)            REFERENCES dbo.IqcInspections(Id),
        CONSTRAINT CK_RTV_Status CHECK (Status IN (N'Draft', N'Approved', N'Dispatched', N'Completed', N'Cancelled'))
    );

    CREATE INDEX IX_VendorReturns_Status ON dbo.VendorReturns (Status, CreatedAt DESC);
END
GO

IF OBJECT_ID('dbo.VendorReturnDetails', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.VendorReturnDetails
    (
        Id             INT           IDENTITY(1,1) NOT NULL,
        VendorReturnId INT           NOT NULL,
        LineNumber     INT           NOT NULL,
        MaterialId     INT           NOT NULL,
        LotId          INT           NULL,
        PackageId      INT           NULL,
        FromBinId      INT           NULL,
        ReturnQuantity DECIMAL(18,4) NOT NULL,
        UnitCost       DECIMAL(18,2) NOT NULL CONSTRAINT DF_RTVD_UnitCost DEFAULT (0),
        LineAmount     DECIMAL(18,2) NOT NULL CONSTRAINT DF_RTVD_Amount   DEFAULT (0),
        Reason         NVARCHAR(500) NULL,

        CONSTRAINT PK_VendorReturnDetails PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_RTVD_Header   FOREIGN KEY (VendorReturnId) REFERENCES dbo.VendorReturns(Id) ON DELETE CASCADE,
        CONSTRAINT FK_RTVD_Lot      FOREIGN KEY (LotId)          REFERENCES dbo.InventoryLots(Id),
        CONSTRAINT FK_RTVD_Package  FOREIGN KEY (PackageId)      REFERENCES dbo.Packages(Id),
        CONSTRAINT CK_RTVD_Qty CHECK (ReturnQuantity > 0)
    );

    CREATE INDEX IX_VendorReturnDetails_Header ON dbo.VendorReturnDetails (VendorReturnId);
END
GO

IF OBJECT_ID('dbo.StocktakeSessions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.StocktakeSessions
    (
        Id               INT            IDENTITY(1,1) NOT NULL,
        SessionNumber    NVARCHAR(32)   NOT NULL,
        WarehouseId      INT            NOT NULL,
        ZoneCode         NVARCHAR(32)   NULL,
        CountType        NVARCHAR(24)   NOT NULL CONSTRAINT DF_Stocktake_Type   DEFAULT (N'CycleCount'),
        Status           NVARCHAR(24)   NOT NULL CONSTRAINT DF_Stocktake_Status DEFAULT (N'Counting'),
        FreezeInventory  BIT            NOT NULL CONSTRAINT DF_Stocktake_Freeze DEFAULT (0),
        SnapshotAt       DATETIME2(3)   NOT NULL CONSTRAINT DF_Stocktake_SnapAt DEFAULT (SYSUTCDATETIME()),
        Notes            NVARCHAR(1000) NULL,
        CreatedByUserId  INT            NOT NULL,
        ApprovedByUserId INT            NULL,
        ApprovedAt       DATETIME2(3)   NULL,
        CreatedAt        DATETIME2(3)   NOT NULL CONSTRAINT DF_Stocktake_Create DEFAULT (SYSUTCDATETIME()),
        RowVersion       ROWVERSION     NOT NULL,

        CONSTRAINT PK_StocktakeSessions PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_StocktakeSessions_Number UNIQUE (SessionNumber),
        CONSTRAINT CK_Stocktake_Type   CHECK (CountType IN (N'CycleCount', N'FullStocktake')),
        CONSTRAINT CK_Stocktake_Status CHECK (Status IN (N'Draft', N'Counting', N'PendingApproval', N'Approved', N'Cancelled'))
    );

    CREATE INDEX IX_Stocktake_Status ON dbo.StocktakeSessions (Status, CreatedAt DESC);
END
GO

IF OBJECT_ID('dbo.StocktakeLines', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.StocktakeLines
    (
        Id               INT              IDENTITY(1,1) NOT NULL,
        SessionId        INT              NOT NULL,
        MaterialId       INT              NOT NULL,
        LotId            INT              NULL,
        BinId            INT              NULL,
        SystemQty        DECIMAL(18,4)    NOT NULL,
        CountedQty       DECIMAL(18,4)    NULL,
        VarianceQty      AS (CASE WHEN CountedQty IS NULL THEN NULL ELSE CountedQty - SystemQty END) PERSISTED,
        AdjustmentReason NVARCHAR(500)    NULL,
        CountedByUserId  INT              NULL,
        CountedAt        DATETIME2(3)     NULL,
        ScanId           UNIQUEIDENTIFIER NULL,

        CONSTRAINT PK_StocktakeLines PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_StocktakeLines_Session  FOREIGN KEY (SessionId)       REFERENCES dbo.StocktakeSessions(Id) ON DELETE CASCADE,
        CONSTRAINT FK_StocktakeLines_Lot      FOREIGN KEY (LotId)           REFERENCES dbo.InventoryLots(Id)
    );

    CREATE INDEX IX_StocktakeLines_Session ON dbo.StocktakeLines (SessionId);
END
GO
