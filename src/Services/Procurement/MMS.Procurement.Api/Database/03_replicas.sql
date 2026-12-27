/* Ban sao du lieu cua MasterData va Identity, chi ghi boi ReplicaHandler. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.UserReplicas','U') IS NULL
CREATE TABLE dbo.UserReplicas
(
    Id INT NOT NULL CONSTRAINT PK_UserReplicas PRIMARY KEY,
    UserName NVARCHAR(64) NOT NULL,
    FullName NVARCHAR(200) NOT NULL,
    DepartmentId INT NULL,
    IsActive BIT NOT NULL,
    Email NVARCHAR(256) NULL,
    PhoneNumber NVARCHAR(32) NULL,
    JobTitle NVARCHAR(128) NULL,
    Roles NVARCHAR(MAX) NULL,
    Version BIGINT NOT NULL
);
GO

IF OBJECT_ID('dbo.DepartmentReplicas','U') IS NULL
CREATE TABLE dbo.DepartmentReplicas
(
    Id INT NOT NULL CONSTRAINT PK_DepartmentReplicas PRIMARY KEY,
    Code NVARCHAR(64) NOT NULL,
    Name NVARCHAR(200) NOT NULL,
    IsActive BIT NOT NULL,
    ManagerUserId INT NULL,
    Version BIGINT NOT NULL
);
GO

IF OBJECT_ID('dbo.MaterialReplicas','U') IS NULL
CREATE TABLE dbo.MaterialReplicas
(
    Id INT NOT NULL CONSTRAINT PK_MaterialReplicas PRIMARY KEY,
    MaterialCode NVARCHAR(64) NOT NULL,
    MaterialName NVARCHAR(300) NOT NULL,
    Description NVARCHAR(MAX) NULL,
    CategoryId INT NOT NULL,
    UomId INT NOT NULL,
    SupplierId INT NULL,
    DefaultWarehouseId INT NULL,
    DestinationWarehouseId INT NULL,
    DefaultBinId INT NULL,
    ExpiryDate DATE NULL,
    MaterialRoutingType NVARCHAR(32) NOT NULL,
    BudgetRequired BIT NOT NULL,
    PackingRequired BIT NOT NULL,
    MasterMaterialSize DECIMAL(18,4) NOT NULL,
    AllowSizeRounding BIT NOT NULL,
    FIFORequired BIT NOT NULL,
    StandardPrice DECIMAL(18,2) NOT NULL,
    MinStockLevel DECIMAL(18,4) NULL,
    IsActive BIT NOT NULL,
    PickingStrategy NVARCHAR(16) NOT NULL,
    Version BIGINT NOT NULL
);
GO

IF OBJECT_ID('dbo.UnitReplicas','U') IS NULL
CREATE TABLE dbo.UnitReplicas
(
    Id INT NOT NULL CONSTRAINT PK_UnitReplicas PRIMARY KEY,
    Code NVARCHAR(32) NOT NULL,
    Name NVARCHAR(200) NOT NULL,
    IsActive BIT NOT NULL,
    Version BIGINT NOT NULL
);
GO

IF OBJECT_ID('dbo.WarehouseReplicas','U') IS NULL
CREATE TABLE dbo.WarehouseReplicas
(
    Id INT NOT NULL CONSTRAINT PK_WarehouseReplicas PRIMARY KEY,
    Code NVARCHAR(64) NOT NULL,
    Name NVARCHAR(200) NOT NULL,
    WarehouseType NVARCHAR(32) NOT NULL,
    IsActive BIT NOT NULL,
    Version BIGINT NOT NULL
);
GO

IF OBJECT_ID('dbo.BinReplicas','U') IS NULL
CREATE TABLE dbo.BinReplicas
(
    Id INT NOT NULL CONSTRAINT PK_BinReplicas PRIMARY KEY,
    WarehouseId INT NOT NULL,
    Code NVARCHAR(64) NOT NULL,
    Name NVARCHAR(200) NULL,
    ZoneCode NVARCHAR(64) NULL,
    RackCode NVARCHAR(64) NULL,
    ShelfLevel NVARCHAR(64) NULL,
    BinPurpose NVARCHAR(32) NOT NULL,
    IsActive BIT NOT NULL,
    Version BIGINT NOT NULL
);
GO

IF OBJECT_ID('dbo.ShortageReasonReplicas','U') IS NULL
CREATE TABLE dbo.ShortageReasonReplicas
(
    Id INT NOT NULL CONSTRAINT PK_ShortageReasonReplicas PRIMARY KEY,
    Code NVARCHAR(64) NOT NULL,
    NameEn NVARCHAR(200) NOT NULL,
    NameVi NVARCHAR(200) NOT NULL,
    Scope NVARCHAR(32) NOT NULL,
    SortOrder INT NOT NULL,
    IsActive BIT NOT NULL,
    Version BIGINT NOT NULL
);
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

IF OBJECT_ID('dbo.RolePermissionReplicas','U') IS NULL
CREATE TABLE dbo.RolePermissionReplicas
(
    RoleId      INT           NOT NULL CONSTRAINT PK_RolePermissionReplicas PRIMARY KEY,
    RoleCode    NVARCHAR(64)  NOT NULL,
    IsActive    BIT           NOT NULL,
    Permissions NVARCHAR(MAX) NOT NULL,
    Version     BIGINT        NOT NULL
);
GO

