/* Bang thuoc so huu cua service nay. Khong co FK sang service khac. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF TYPE_ID('dbo.IntIdList') IS NULL
    CREATE TYPE dbo.IntIdList AS TABLE (Id INT NOT NULL PRIMARY KEY);
GO

IF OBJECT_ID('dbo.Departments','U') IS NULL
BEGIN
CREATE TABLE dbo.[Departments]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(32) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [ManagerUserId] INT NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_Departments_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_Departments_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedBy] INT NULL,
    [UpdatedAt] DATETIME2(3) NULL,
    [UpdatedBy] INT NULL,
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_Departments] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Departments_Code] UNIQUE NONCLUSTERED ([Code])
);

END
GO

IF OBJECT_ID('dbo.Warehouses','U') IS NULL
BEGIN
CREATE TABLE dbo.[Warehouses]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(32) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [WarehouseType] NVARCHAR(32) NOT NULL CONSTRAINT [DF_Warehouses_Type] DEFAULT (N'Other'),
    [Description] NVARCHAR(256) NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_Warehouses_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_Warehouses_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedBy] INT NULL,
    [UpdatedAt] DATETIME2(3) NULL,
    [UpdatedBy] INT NULL,
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_Warehouses] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Warehouses_Code] UNIQUE NONCLUSTERED ([Code]),
    CONSTRAINT [CK_Warehouses_Type] CHECK ([WarehouseType]=N'Other' OR [WarehouseType]=N'Special' OR [WarehouseType]=N'Paint' OR [WarehouseType]=N'GPS')
);

END
GO

IF OBJECT_ID('dbo.WarehouseBins','U') IS NULL
BEGIN
CREATE TABLE dbo.[WarehouseBins]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [WarehouseId] INT NOT NULL,
    [Code] NVARCHAR(32) NOT NULL,
    [Name] NVARCHAR(128) NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_WarehouseBins_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_WarehouseBins_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedBy] INT NULL,
    [UpdatedAt] DATETIME2(3) NULL,
    [UpdatedBy] INT NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [ZoneCode] NVARCHAR(32) NULL,
    [RackCode] NVARCHAR(32) NULL,
    [ShelfLevel] NVARCHAR(16) NULL,
    [BinPurpose] NVARCHAR(24) NOT NULL CONSTRAINT [DF_WarehouseBins_Purpose] DEFAULT (N'Storage'),
    CONSTRAINT [PK_WarehouseBins] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_WarehouseBins_Warehouse_Code] UNIQUE NONCLUSTERED ([WarehouseId], [Code]),
    CONSTRAINT [CK_WarehouseBins_Purpose] CHECK ([BinPurpose]=N'Dispatch' OR [BinPurpose]=N'NG_Scrap' OR [BinPurpose]=N'Quarantine' OR [BinPurpose]=N'Receiving' OR [BinPurpose]=N'Storage'),
    CONSTRAINT [FK_WarehouseBins_Warehouses] FOREIGN KEY ([WarehouseId]) REFERENCES dbo.[Warehouses] ([Id])
);
CREATE INDEX [IX_WarehouseBins_WarehouseId] ON dbo.[WarehouseBins] ([WarehouseId]) INCLUDE ([Code], [Name], [IsActive]);
END
GO

IF OBJECT_ID('dbo.Suppliers','U') IS NULL
BEGIN
CREATE TABLE dbo.[Suppliers]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(32) NOT NULL,
    [Name] NVARCHAR(200) NOT NULL,
    [ContactName] NVARCHAR(128) NULL,
    [Email] NVARCHAR(256) NULL,
    [Phone] NVARCHAR(32) NULL,
    [Address] NVARCHAR(500) NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_Suppliers_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_Suppliers_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedBy] INT NULL,
    [UpdatedAt] DATETIME2(3) NULL,
    [UpdatedBy] INT NULL,
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_Suppliers] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Suppliers_Code] UNIQUE NONCLUSTERED ([Code])
);

END
GO

IF OBJECT_ID('dbo.MaterialCategories','U') IS NULL
BEGIN
CREATE TABLE dbo.[MaterialCategories]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(32) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_MaterialCategories_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_MaterialCategories_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_MaterialCategories] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_MaterialCategories_Code] UNIQUE NONCLUSTERED ([Code])
);

END
GO

IF OBJECT_ID('dbo.UnitsOfMeasure','U') IS NULL
BEGIN
CREATE TABLE dbo.[UnitsOfMeasure]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(16) NOT NULL,
    [Name] NVARCHAR(64) NOT NULL,
    [DecimalPlaces] TINYINT NOT NULL CONSTRAINT [DF_UnitsOfMeasure_Decimals] DEFAULT ((0)),
    [IsActive] BIT NOT NULL CONSTRAINT [DF_UnitsOfMeasure_IsActive] DEFAULT ((1)),
    CONSTRAINT [PK_UnitsOfMeasure] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_UnitsOfMeasure_Code] UNIQUE NONCLUSTERED ([Code]),
    CONSTRAINT [CK_UnitsOfMeasure_Decimals] CHECK ([DecimalPlaces]>=(0) AND [DecimalPlaces]<=(4))
);

END
GO

IF OBJECT_ID('dbo.ShortageReasons','U') IS NULL
BEGIN
CREATE TABLE dbo.[ShortageReasons]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(16) NOT NULL,
    [NameEn] NVARCHAR(128) NOT NULL,
    [NameVi] NVARCHAR(128) NOT NULL,
    [Scope] NVARCHAR(16) NOT NULL CONSTRAINT [DF_ShortageReasons_Scope] DEFAULT (N'Both'),
    [SortOrder] INT NOT NULL CONSTRAINT [DF_ShortageReasons_Sort] DEFAULT ((0)),
    [IsActive] BIT NOT NULL CONSTRAINT [DF_ShortageReasons_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_ShortageReasons_Created] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_ShortageReasons] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_ShortageReasons_Code] UNIQUE NONCLUSTERED ([Code]),
    CONSTRAINT [CK_ShortageReasons_Scope] CHECK ([Scope]=N'Both' OR [Scope]=N'Receiving' OR [Scope]=N'Picking')
);
CREATE INDEX [IX_ShortageReasons_Scope] ON dbo.[ShortageReasons] ([Scope], [IsActive]) INCLUDE ([SortOrder]);
END
GO

IF OBJECT_ID('dbo.SystemConfig','U') IS NULL
BEGIN
CREATE TABLE dbo.[SystemConfig]
(
    [ConfigKey] NVARCHAR(128) NOT NULL,
    [ConfigValue] NVARCHAR(512) NOT NULL,
    [ValueType] NVARCHAR(16) NOT NULL CONSTRAINT [DF_SystemConfig_ValueType] DEFAULT (N'string'),
    [Description] NVARCHAR(256) NULL,
    [UpdatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_SystemConfig_UpdatedAt] DEFAULT (sysutcdatetime()),
    [UpdatedBy] INT NULL,
    CONSTRAINT [PK_SystemConfig] PRIMARY KEY CLUSTERED ([ConfigKey]),
    CONSTRAINT [CK_SystemConfig_ValueType] CHECK ([ValueType]=N'json' OR [ValueType]=N'bool' OR [ValueType]=N'decimal' OR [ValueType]=N'int' OR [ValueType]=N'string')
);

END
GO

IF OBJECT_ID('dbo.Materials','U') IS NULL
BEGIN
CREATE TABLE dbo.[Materials]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [MaterialCode] NVARCHAR(32) NOT NULL,
    [MaterialName] NVARCHAR(200) NOT NULL,
    [Description] NVARCHAR(500) NULL,
    [CategoryId] INT NOT NULL,
    [UomId] INT NOT NULL,
    [DefaultWarehouseId] INT NULL,
    [DestinationWarehouseId] INT NULL,
    [BudgetRequired] BIT NOT NULL CONSTRAINT [DF_Materials_BudgetRequired] DEFAULT ((1)),
    [PackingRequired] BIT NOT NULL CONSTRAINT [DF_Materials_PackingRequired] DEFAULT ((1)),
    [MasterMaterialSize] DECIMAL(18,4) NOT NULL CONSTRAINT [DF_Materials_MasterSize] DEFAULT ((1)),
    [FIFORequired] BIT NOT NULL CONSTRAINT [DF_Materials_FIFORequired] DEFAULT ((1)),
    [StandardPrice] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_Materials_StandardPrice] DEFAULT ((0)),
    [MinStockLevel] DECIMAL(18,4) NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_Materials_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_Materials_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedBy] INT NULL,
    [UpdatedAt] DATETIME2(3) NULL,
    [UpdatedBy] INT NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [SupplierId] INT NULL,
    [AllowSizeRounding] BIT NOT NULL CONSTRAINT [DF_Materials_AllowSizeRounding] DEFAULT ((0)),
    [MaterialRoutingType] NVARCHAR(24) NOT NULL CONSTRAINT [DF_Materials_RoutingType] DEFAULT (N'Normal'),
    [DefaultBinId] INT NULL,
    [ExpiryDate] DATE NULL,
    [RequiresIqc] BIT NOT NULL CONSTRAINT [DF_Materials_RequiresIqc] DEFAULT ((0)),
    [PickingStrategy] NVARCHAR(8) NOT NULL CONSTRAINT [DF_Materials_PickingStrategy] DEFAULT (N'FIFO'),
    [MaxStockLevel] DECIMAL(18,4) NULL,
    [SafetyStockLevel] DECIMAL(18,4) NULL,
    [ExpiryWarningDays] INT NOT NULL CONSTRAINT [DF_Materials_ExpiryWarnDays] DEFAULT ((30)),
    CONSTRAINT [PK_Materials] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Materials_MaterialCode] UNIQUE NONCLUSTERED ([MaterialCode]),
    CONSTRAINT [CK_Materials_RoutingType] CHECK ([MaterialRoutingType]=N'Special' OR [MaterialRoutingType]=N'Paint' OR [MaterialRoutingType]=N'Normal'),
    CONSTRAINT [CK_Materials_MasterSize] CHECK ([MasterMaterialSize]>(0)),
    CONSTRAINT [CK_Materials_StandardPrice] CHECK ([StandardPrice]>=(0)),
    CONSTRAINT [CK_Materials_MinStock] CHECK ([MinStockLevel] IS NULL OR [MinStockLevel]>=(0)),
    CONSTRAINT [CK_Materials_PackingSize] CHECK ([PackingRequired]=(0) OR [MasterMaterialSize]>=(1)),
    CONSTRAINT [CK_Materials_PickingStrategy] CHECK ([PickingStrategy]=N'FEFO' OR [PickingStrategy]=N'FIFO'),
    CONSTRAINT [FK_Materials_Categories] FOREIGN KEY ([CategoryId]) REFERENCES dbo.[MaterialCategories] ([Id]),
    CONSTRAINT [FK_Materials_Uom] FOREIGN KEY ([UomId]) REFERENCES dbo.[UnitsOfMeasure] ([Id]),
    CONSTRAINT [FK_Materials_DefaultWh] FOREIGN KEY ([DefaultWarehouseId]) REFERENCES dbo.[Warehouses] ([Id]),
    CONSTRAINT [FK_Materials_DestWh] FOREIGN KEY ([DestinationWarehouseId]) REFERENCES dbo.[Warehouses] ([Id]),
    CONSTRAINT [FK_Materials_DefaultBin] FOREIGN KEY ([DefaultBinId]) REFERENCES dbo.[WarehouseBins] ([Id]),
    CONSTRAINT [FK_Materials_Suppliers] FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] ([Id])
);
CREATE INDEX [IX_Materials_CategoryId] ON dbo.[Materials] ([CategoryId]) INCLUDE ([MaterialCode], [MaterialName], [IsActive]);
CREATE INDEX [IX_Materials_DefaultWarehouseId] ON dbo.[Materials] ([DefaultWarehouseId]);
CREATE INDEX [IX_Materials_MaterialName] ON dbo.[Materials] ([MaterialName]) INCLUDE ([MaterialCode], [IsActive]);
CREATE INDEX [IX_Materials_SupplierId] ON dbo.[Materials] ([SupplierId]) WHERE ([SupplierId] IS NOT NULL);
END
GO

IF OBJECT_ID('dbo.MaterialUomConversions','U') IS NULL
BEGIN
CREATE TABLE dbo.[MaterialUomConversions]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [MaterialId] INT NOT NULL,
    [FromUomId] INT NOT NULL,
    [ToUomId] INT NOT NULL,
    [ConversionFactor] DECIMAL(18,6) NOT NULL,
    [IsDefaultPurchaseUom] BIT NOT NULL CONSTRAINT [DF_MatUomConv_DefaultPO] DEFAULT ((0)),
    [IsActive] BIT NOT NULL CONSTRAINT [DF_MatUomConv_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_MatUomConv_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedBy] INT NULL,
    CONSTRAINT [PK_MaterialUomConversions] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_MaterialUomConversions] UNIQUE NONCLUSTERED ([MaterialId], [FromUomId], [ToUomId]),
    CONSTRAINT [CK_MatUomConv_Factor] CHECK ([ConversionFactor]>(0)),
    CONSTRAINT [CK_MatUomConv_DiffUom] CHECK ([FromUomId]<>[ToUomId]),
    CONSTRAINT [FK_MatUomConv_Material] FOREIGN KEY ([MaterialId]) REFERENCES dbo.[Materials] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_MatUomConv_FromUom] FOREIGN KEY ([FromUomId]) REFERENCES dbo.[UnitsOfMeasure] ([Id]),
    CONSTRAINT [FK_MatUomConv_ToUom] FOREIGN KEY ([ToUomId]) REFERENCES dbo.[UnitsOfMeasure] ([Id])
);
CREATE INDEX [IX_MatUomConv_Material] ON dbo.[MaterialUomConversions] ([MaterialId]) WHERE ([IsActive]=(1));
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

