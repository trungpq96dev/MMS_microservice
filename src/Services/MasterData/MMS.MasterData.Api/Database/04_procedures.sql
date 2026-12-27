/* Stored procedure, tach tu ban monolith. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ============================================================= AUDIT LOGS == */

CREATE OR ALTER PROCEDURE dbo.usp_AuditLogs_Insert
    @UserId        INT              = NULL,
    @UserName      NVARCHAR(64)     = NULL,
    @Action        NVARCHAR(64),
    @EntityType    NVARCHAR(64),
    @EntityId      NVARCHAR(64)     = NULL,
    @OldValue      NVARCHAR(MAX)    = NULL,
    @NewValue      NVARCHAR(MAX)    = NULL,
    @DeviceId      NVARCHAR(128)    = NULL,
    @IPAddress     NVARCHAR(64)     = NULL,
    @Description   NVARCHAR(500)    = NULL,
    @CorrelationId UNIQUEIDENTIFIER = NULL,
    @CreatedAt     DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.AuditLogs
        (UserId, UserName, Action, EntityType, EntityId, OldValue, NewValue,
         DeviceId, IPAddress, Description, CorrelationId, CreatedAt)
    VALUES
        (@UserId, @UserName, @Action, @EntityType, @EntityId, @OldValue, @NewValue,
         @DeviceId, @IPAddress, @Description, @CorrelationId, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Departments_GetByCode
    @Code NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT d.Id, d.Code, d.Name, d.ManagerUserId, d.IsActive,
           d.CreatedAt, d.CreatedBy, d.UpdatedAt, d.UpdatedBy, d.RowVersion,
           mu.FullName AS ManagerUserName
    FROM dbo.Departments d
    LEFT JOIN dbo.UserReplicas mu ON mu.Id = d.ManagerUserId
    WHERE d.Code = @Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Departments_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT d.Id, d.Code, d.Name, d.ManagerUserId, d.IsActive,
           d.CreatedAt, d.CreatedBy, d.UpdatedAt, d.UpdatedBy, d.RowVersion,
           mu.FullName AS ManagerUserName
    FROM dbo.Departments d
    LEFT JOIN dbo.UserReplicas mu ON mu.Id = d.ManagerUserId
    WHERE d.Id = @Id;
END
GO

/* ============================================================= DEPARTMENTS == */

CREATE OR ALTER PROCEDURE dbo.usp_Departments_Insert
    @Code          NVARCHAR(32),
    @Name          NVARCHAR(128),
    @ManagerUserId INT          = NULL,
    @IsActive      BIT,
    @CreatedAt     DATETIME2(3),
    @CreatedBy     INT          = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_dept_ins;

        INSERT INTO dbo.Departments (Code, Name, ManagerUserId, IsActive, CreatedAt, CreatedBy)
        VALUES (@Code, @Name, @ManagerUserId, @IsActive, @CreatedAt, @CreatedBy);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_dept_ins;
        THROW;
    END CATCH
END
GO

/* ============================================================== DEPARTMENTS == */

CREATE OR ALTER PROCEDURE dbo.usp_Departments_Search
    @Search   NVARCHAR(200) = NULL,
    @IsActive BIT           = NULL,
    @SortBy   NVARCHAR(64)  = NULL,
    @SortDesc BIT           = 0,
    @Offset   INT           = 0,
    @PageSize INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Trimmed NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Like    NVARCHAR(204) = CASE WHEN @Trimmed IS NULL THEN NULL ELSE N'%' + @Trimmed + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'code', N'name')
        SET @SortKey = N'code';

    SELECT COUNT(1)
    FROM dbo.Departments d
    WHERE (@Trimmed  IS NULL OR d.Code LIKE @Like OR d.Name LIKE @Like)
      AND (@IsActive IS NULL OR d.IsActive = @IsActive);

    SELECT d.Id, d.Code, d.Name, d.ManagerUserId, d.IsActive,
           d.CreatedAt, d.CreatedBy, d.UpdatedAt, d.UpdatedBy, d.RowVersion,
           mu.FullName AS ManagerUserName
    FROM dbo.Departments d
    LEFT JOIN dbo.UserReplicas mu ON mu.Id = d.ManagerUserId
    WHERE (@Trimmed  IS NULL OR d.Code LIKE @Like OR d.Name LIKE @Like)
      AND (@IsActive IS NULL OR d.IsActive = @IsActive)
    ORDER BY
        CASE WHEN @SortKey = N'code' AND @SortDesc = 0 THEN d.Code END ASC,
        CASE WHEN @SortKey = N'code' AND @SortDesc = 1 THEN d.Code END DESC,
        CASE WHEN @SortKey = N'name' AND @SortDesc = 0 THEN d.Name END ASC,
        CASE WHEN @SortKey = N'name' AND @SortDesc = 1 THEN d.Name END DESC,
        d.Code ASC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Departments_Update
    @Id            INT,
    @Name          NVARCHAR(128),
    @ManagerUserId INT          = NULL,
    @IsActive      BIT,
    @UpdatedAt     DATETIME2(3) = NULL,
    @UpdatedBy     INT          = NULL,
    @RowVersion    VARBINARY(8)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_dept_upd;

        UPDATE dbo.Departments
        SET    Name          = @Name,
               ManagerUserId = @ManagerUserId,
               IsActive      = @IsActive,
               UpdatedAt     = @UpdatedAt,
               UpdatedBy     = @UpdatedBy
        WHERE  Id = @Id AND RowVersion = @RowVersion;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_dept_upd;
        THROW;
    END CATCH
END
GO

/* ================================================================= LOOKUPS == */

CREATE OR ALTER PROCEDURE dbo.usp_Lookups_GetCategories
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, IsActive, CreatedAt
    FROM dbo.MaterialCategories
    WHERE IsActive = 1
    ORDER BY Name;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Lookups_GetSuppliers
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, ContactName, Email, Phone, Address, IsActive,
           CreatedAt, CreatedBy, UpdatedAt, UpdatedBy, RowVersion
    FROM dbo.Suppliers
    WHERE IsActive = 1
    ORDER BY Name;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Lookups_GetSystemConfig
AS
BEGIN
    SET NOCOUNT ON;

    SELECT ConfigKey, ConfigValue, ValueType, Description, UpdatedAt, UpdatedBy
    FROM dbo.SystemConfig;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Lookups_GetSystemConfigValue
    @Key NVARCHAR(128)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (1) ConfigValue
    FROM dbo.SystemConfig
    WHERE ConfigKey = @Key;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Lookups_GetUnitsOfMeasure
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, DecimalPlaces, IsActive
    FROM dbo.UnitsOfMeasure
    WHERE IsActive = 1
    ORDER BY Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MaterialCategories_GetByCode
    @Code NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, IsActive, CreatedAt
    FROM dbo.MaterialCategories
    WHERE Code = @Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MaterialCategories_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT c.Id, c.Code, c.Name, c.IsActive, c.CreatedAt,
           COUNT(m.Id) AS MaterialCount
    FROM dbo.MaterialCategories c
    LEFT JOIN dbo.Materials m ON m.CategoryId = c.Id
    WHERE c.Id = @Id
    GROUP BY c.Id, c.Code, c.Name, c.IsActive, c.CreatedAt;
END
GO

/* ===================================================== MATERIAL CATEGORIES == */

CREATE OR ALTER PROCEDURE dbo.usp_MaterialCategories_Insert
    @Code      NVARCHAR(32),
    @Name      NVARCHAR(128),
    @IsActive  BIT,
    @CreatedAt DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_cat_ins;

        INSERT INTO dbo.MaterialCategories (Code, Name, IsActive, CreatedAt)
        VALUES (@Code, @Name, @IsActive, @CreatedAt);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_cat_ins;
        THROW;
    END CATCH
END
GO

/* =============================================== MATERIAL CATEGORIES CRUD == */

CREATE OR ALTER PROCEDURE dbo.usp_MaterialCategories_ListAll
AS
BEGIN
    SET NOCOUNT ON;

    SELECT c.Id, c.Code, c.Name, c.IsActive, c.CreatedAt,
           COUNT(m.Id) AS MaterialCount
    FROM dbo.MaterialCategories c
    LEFT JOIN dbo.Materials m ON m.CategoryId = c.Id
    GROUP BY c.Id, c.Code, c.Name, c.IsActive, c.CreatedAt
    ORDER BY c.Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MaterialCategories_Update
    @Id       INT,
    @Name     NVARCHAR(128),
    @IsActive BIT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_cat_upd;

        UPDATE dbo.MaterialCategories
        SET    Name     = @Name,
               IsActive = @IsActive
        WHERE  Id = @Id;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_cat_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MaterialUomConversions_Delete
    @Id         INT,
    @MaterialId INT
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM dbo.MaterialUomConversions
    WHERE Id = @Id AND MaterialId = @MaterialId;

    SELECT @@ROWCOUNT;
END
GO

/* --------------------------------- 5. MaterialUomConversions SPs ----------- */
CREATE OR ALTER PROCEDURE dbo.usp_MaterialUomConversions_GetByMaterial
    @MaterialId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT c.Id,
           c.MaterialId,
           c.FromUomId,
           fu.Code AS FromUomCode,
           fu.Name AS FromUomName,
           c.ToUomId,
           tu.Code AS ToUomCode,
           tu.Name AS ToUomName,
           c.ConversionFactor,
           c.IsDefaultPurchaseUom,
           c.IsActive
    FROM   dbo.MaterialUomConversions c
    JOIN   dbo.UnitsOfMeasure fu ON fu.Id = c.FromUomId
    JOIN   dbo.UnitsOfMeasure tu ON tu.Id = c.ToUomId
    WHERE  c.MaterialId = @MaterialId
      AND  c.IsActive = 1
    ORDER BY c.IsDefaultPurchaseUom DESC, fu.Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MaterialUomConversions_Upsert
    @MaterialId           INT,
    @FromUomId            INT,
    @ToUomId              INT,
    @ConversionFactor     DECIMAL(18,6),
    @IsDefaultPurchaseUom BIT = 0,
    @CreatedBy            INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @IsDefaultPurchaseUom = 1
    BEGIN
        UPDATE dbo.MaterialUomConversions
        SET    IsDefaultPurchaseUom = 0
        WHERE  MaterialId = @MaterialId;
    END

    IF EXISTS (
        SELECT 1 FROM dbo.MaterialUomConversions
        WHERE MaterialId = @MaterialId AND FromUomId = @FromUomId AND ToUomId = @ToUomId
    )
    BEGIN
        UPDATE dbo.MaterialUomConversions
        SET    ConversionFactor     = @ConversionFactor,
               IsDefaultPurchaseUom = @IsDefaultPurchaseUom,
               IsActive             = 1
        WHERE  MaterialId = @MaterialId AND FromUomId = @FromUomId AND ToUomId = @ToUomId;

        SELECT Id FROM dbo.MaterialUomConversions
        WHERE  MaterialId = @MaterialId AND FromUomId = @FromUomId AND ToUomId = @ToUomId;
        RETURN;
    END

    INSERT INTO dbo.MaterialUomConversions
        (MaterialId, FromUomId, ToUomId, ConversionFactor, IsDefaultPurchaseUom, IsActive, CreatedBy)
    VALUES
        (@MaterialId, @FromUomId, @ToUomId, @ConversionFactor, @IsDefaultPurchaseUom, 1, @CreatedBy);

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Materials_GetByCode
    @MaterialCode NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT m.Id, m.MaterialCode, m.MaterialName, m.Description, m.CategoryId, m.UomId,
           m.SupplierId,
           m.DefaultWarehouseId, m.DestinationWarehouseId, m.DefaultBinId, m.ExpiryDate, m.MaterialRoutingType,
           m.BudgetRequired, m.PackingRequired,
           m.MasterMaterialSize, m.AllowSizeRounding, m.FIFORequired, m.StandardPrice, m.MinStockLevel, m.IsActive,
           m.CreatedAt, m.CreatedBy, m.UpdatedAt, m.UpdatedBy, m.RowVersion,
           c.Code   AS CategoryCode,  c.Name  AS CategoryName,
           u.Code   AS UomCode,       u.Name  AS UomName,
           sup.Code AS SupplierCode,  sup.Name AS SupplierName,
           dw.Code  AS DefaultWarehouseCode,     dw.Name AS DefaultWarehouseName,
           sw.Code  AS DestinationWarehouseCode, sw.Name AS DestinationWarehouseName,
           db.Code  AS DefaultBinCode,           db.Name AS DefaultBinName
    FROM dbo.Materials m
    JOIN      dbo.MaterialCategories c   ON c.Id   = m.CategoryId
    JOIN      dbo.UnitsOfMeasure     u   ON u.Id   = m.UomId
    LEFT JOIN dbo.Suppliers          sup ON sup.Id = m.SupplierId
    LEFT JOIN dbo.Warehouses         dw  ON dw.Id  = m.DefaultWarehouseId
    LEFT JOIN dbo.Warehouses         sw  ON sw.Id  = m.DestinationWarehouseId
    LEFT JOIN dbo.WarehouseBins      db  ON db.Id  = m.DefaultBinId
    WHERE m.MaterialCode = @MaterialCode;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Materials_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT m.Id, m.MaterialCode, m.MaterialName, m.Description, m.CategoryId, m.UomId,
           m.SupplierId,
           m.DefaultWarehouseId, m.DestinationWarehouseId, m.DefaultBinId, m.ExpiryDate, m.MaterialRoutingType,
           m.BudgetRequired, m.PackingRequired,
           m.MasterMaterialSize, m.AllowSizeRounding, m.FIFORequired, m.StandardPrice, m.MinStockLevel, m.IsActive,
           m.CreatedAt, m.CreatedBy, m.UpdatedAt, m.UpdatedBy, m.RowVersion,
           c.Code   AS CategoryCode,  c.Name  AS CategoryName,
           u.Code   AS UomCode,       u.Name  AS UomName,
           sup.Code AS SupplierCode,  sup.Name AS SupplierName,
           dw.Code  AS DefaultWarehouseCode,     dw.Name AS DefaultWarehouseName,
           sw.Code  AS DestinationWarehouseCode, sw.Name AS DestinationWarehouseName,
           db.Code  AS DefaultBinCode,           db.Name AS DefaultBinName
    FROM dbo.Materials m
    JOIN      dbo.MaterialCategories c   ON c.Id   = m.CategoryId
    JOIN      dbo.UnitsOfMeasure     u   ON u.Id   = m.UomId
    LEFT JOIN dbo.Suppliers          sup ON sup.Id = m.SupplierId
    LEFT JOIN dbo.Warehouses         dw  ON dw.Id  = m.DefaultWarehouseId
    LEFT JOIN dbo.Warehouses         sw  ON sw.Id  = m.DestinationWarehouseId
    LEFT JOIN dbo.WarehouseBins      db  ON db.Id  = m.DefaultBinId
    WHERE m.Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Materials_Insert
    @MaterialCode           NVARCHAR(32),
    @MaterialName           NVARCHAR(200),
    @Description            NVARCHAR(500)  = NULL,
    @CategoryId             INT,
    @UomId                  INT,
    @SupplierId             INT            = NULL,
    @DefaultWarehouseId     INT            = NULL,
    @DestinationWarehouseId INT            = NULL,
    @DefaultBinId           INT            = NULL,
    @ExpiryDate             DATE           = NULL,
    @MaterialRoutingType    NVARCHAR(24)   = N'Normal',
    @BudgetRequired         BIT,
    @PackingRequired        BIT,
    @MasterMaterialSize     DECIMAL(18,4),
    @AllowSizeRounding      BIT            = 0,
    @FIFORequired           BIT,
    @StandardPrice          DECIMAL(18,2),
    @MinStockLevel          DECIMAL(18,4)  = NULL,
    @IsActive               BIT,
    @CreatedAt              DATETIME2(3),
    @CreatedBy              INT            = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mat_ins;

        INSERT INTO dbo.Materials
            (MaterialCode, MaterialName, Description, CategoryId, UomId, SupplierId,
             DefaultWarehouseId, DestinationWarehouseId, DefaultBinId, ExpiryDate, MaterialRoutingType,
             BudgetRequired, PackingRequired,
             MasterMaterialSize, AllowSizeRounding, FIFORequired, StandardPrice, MinStockLevel, IsActive,
             CreatedAt, CreatedBy)
        VALUES
            (@MaterialCode, @MaterialName, @Description, @CategoryId, @UomId, @SupplierId,
             @DefaultWarehouseId, @DestinationWarehouseId, @DefaultBinId, @ExpiryDate,
             ISNULL(NULLIF(@MaterialRoutingType, N''), N'Normal'),
             @BudgetRequired, @PackingRequired,
             @MasterMaterialSize, @AllowSizeRounding, @FIFORequired, @StandardPrice, @MinStockLevel, @IsActive,
             @CreatedAt, @CreatedBy);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mat_ins;
        THROW;
    END CATCH
END
GO

/* ==================================================== 2. usp_Materials_* == */

CREATE OR ALTER PROCEDURE dbo.usp_Materials_Search
    @MaterialCode        NVARCHAR(200) = NULL,   -- cột Code
    @MaterialName        NVARCHAR(200) = NULL,   -- cột Material Name
    @IsActive            BIT           = NULL,
    @OnlyValid           BIT           = NULL,
    @CategoryId          INT           = NULL,
    @WarehouseId         INT           = NULL,
    @SupplierId          INT           = NULL,
    @AllowSizeRounding   BIT           = NULL,
    @MaterialRoutingType NVARCHAR(24)  = NULL,
    @SortBy              NVARCHAR(64)  = NULL,
    @SortDesc            BIT           = 0,
    @Offset              INT           = 0,
    @PageSize            INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    /* Mỗi cột một tham số thay cho một ô tìm kiếm gộp: ô gộp OR qua nhiều cột
       nên quét toàn bảng. Nhà cung cấp và nhóm vật tư đã có select riêng ở
       thanh lọc nên không cần ô text cho hai cột đó. */
    DECLARE @CodeLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@MaterialCode)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@MaterialCode)) + N'%' END;
    DECLARE @NameLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@MaterialName)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@MaterialName)) + N'%' END;
    DECLARE @Today    DATE          = CAST(GETDATE() AS DATE);

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'materialcode', N'materialname', N'categoryname', N'suppliername', N'standardprice', N'createdat', N'allowsizerounding', N'materialroutingtype', N'expirydate')
        SET @SortKey = N'materialcode';

    SELECT COUNT(1)
    FROM dbo.Materials m
    LEFT JOIN dbo.Suppliers sup ON sup.Id = m.SupplierId
    WHERE (@CodeLike            IS NULL OR m.MaterialCode LIKE @CodeLike)
      AND (@NameLike            IS NULL OR m.MaterialName LIKE @NameLike)
      AND (@IsActive            IS NULL OR m.IsActive = @IsActive)
      AND (@OnlyValid           IS NULL OR @OnlyValid = 0
           OR (m.IsActive = 1 AND (m.ExpiryDate IS NULL OR m.ExpiryDate >= @Today)))
      AND (@CategoryId          IS NULL OR m.CategoryId = @CategoryId)
      AND (@WarehouseId         IS NULL OR m.DefaultWarehouseId = @WarehouseId OR m.DestinationWarehouseId = @WarehouseId)
      AND (@SupplierId          IS NULL OR m.SupplierId = @SupplierId)
      AND (@AllowSizeRounding   IS NULL OR m.AllowSizeRounding = @AllowSizeRounding)
      AND (@MaterialRoutingType IS NULL OR m.MaterialRoutingType = @MaterialRoutingType);

    SELECT m.Id, m.MaterialCode, m.MaterialName, m.Description, m.CategoryId, m.UomId,
           m.SupplierId,
           m.DefaultWarehouseId, m.DestinationWarehouseId, m.DefaultBinId, m.ExpiryDate, m.MaterialRoutingType,
           m.BudgetRequired, m.PackingRequired,
           m.MasterMaterialSize, m.AllowSizeRounding, m.FIFORequired, m.StandardPrice, m.MinStockLevel, m.IsActive,
           m.CreatedAt, m.CreatedBy, m.UpdatedAt, m.UpdatedBy, m.RowVersion,
           c.Code   AS CategoryCode,  c.Name  AS CategoryName,
           u.Code   AS UomCode,       u.Name  AS UomName,
           sup.Code AS SupplierCode,  sup.Name AS SupplierName,
           dw.Code  AS DefaultWarehouseCode,     dw.Name AS DefaultWarehouseName,
           sw.Code  AS DestinationWarehouseCode, sw.Name AS DestinationWarehouseName,
           db.Code  AS DefaultBinCode,           db.Name AS DefaultBinName
    FROM dbo.Materials m
    JOIN      dbo.MaterialCategories c   ON c.Id   = m.CategoryId
    JOIN      dbo.UnitsOfMeasure     u   ON u.Id   = m.UomId
    LEFT JOIN dbo.Suppliers          sup ON sup.Id = m.SupplierId
    LEFT JOIN dbo.Warehouses         dw  ON dw.Id  = m.DefaultWarehouseId
    LEFT JOIN dbo.Warehouses         sw  ON sw.Id  = m.DestinationWarehouseId
    LEFT JOIN dbo.WarehouseBins      db  ON db.Id  = m.DefaultBinId
    WHERE (@CodeLike            IS NULL OR m.MaterialCode LIKE @CodeLike)
      AND (@NameLike            IS NULL OR m.MaterialName LIKE @NameLike)
      AND (@IsActive            IS NULL OR m.IsActive = @IsActive)
      AND (@OnlyValid           IS NULL OR @OnlyValid = 0
           OR (m.IsActive = 1 AND (m.ExpiryDate IS NULL OR m.ExpiryDate >= @Today)))
      AND (@CategoryId          IS NULL OR m.CategoryId = @CategoryId)
      AND (@WarehouseId         IS NULL OR m.DefaultWarehouseId = @WarehouseId OR m.DestinationWarehouseId = @WarehouseId)
      AND (@SupplierId          IS NULL OR m.SupplierId = @SupplierId)
      AND (@AllowSizeRounding   IS NULL OR m.AllowSizeRounding = @AllowSizeRounding)
      AND (@MaterialRoutingType IS NULL OR m.MaterialRoutingType = @MaterialRoutingType)
    ORDER BY
        CASE WHEN @SortKey = N'materialcode'        AND @SortDesc = 0 THEN m.MaterialCode        END ASC,
        CASE WHEN @SortKey = N'materialcode'        AND @SortDesc = 1 THEN m.MaterialCode        END DESC,
        CASE WHEN @SortKey = N'materialname'        AND @SortDesc = 0 THEN m.MaterialName        END ASC,
        CASE WHEN @SortKey = N'materialname'        AND @SortDesc = 1 THEN m.MaterialName        END DESC,
        CASE WHEN @SortKey = N'categoryname'        AND @SortDesc = 0 THEN c.Name                END ASC,
        CASE WHEN @SortKey = N'categoryname'        AND @SortDesc = 1 THEN c.Name                END DESC,
        CASE WHEN @SortKey = N'suppliername'        AND @SortDesc = 0 THEN sup.Name              END ASC,
        CASE WHEN @SortKey = N'suppliername'        AND @SortDesc = 1 THEN sup.Name              END DESC,
        CASE WHEN @SortKey = N'allowsizerounding'   AND @SortDesc = 0 THEN CAST(m.AllowSizeRounding AS INT) END ASC,
        CASE WHEN @SortKey = N'allowsizerounding'   AND @SortDesc = 1 THEN CAST(m.AllowSizeRounding AS INT) END DESC,
        CASE WHEN @SortKey = N'materialroutingtype' AND @SortDesc = 0 THEN m.MaterialRoutingType END ASC,
        CASE WHEN @SortKey = N'materialroutingtype' AND @SortDesc = 1 THEN m.MaterialRoutingType END DESC,
        CASE WHEN @SortKey = N'expirydate'          AND @SortDesc = 0 THEN m.ExpiryDate          END ASC,
        CASE WHEN @SortKey = N'expirydate'          AND @SortDesc = 1 THEN m.ExpiryDate          END DESC,
        CASE WHEN @SortKey = N'standardprice'       AND @SortDesc = 0 THEN m.StandardPrice       END ASC,
        CASE WHEN @SortKey = N'standardprice'       AND @SortDesc = 1 THEN m.StandardPrice       END DESC,
        CASE WHEN @SortKey = N'createdat'           AND @SortDesc = 0 THEN m.CreatedAt           END ASC,
        CASE WHEN @SortKey = N'createdat'           AND @SortDesc = 1 THEN m.CreatedAt           END DESC,
        m.MaterialCode ASC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Materials_SetActive
    @Id        INT,
    @IsActive  BIT,
    @UpdatedBy INT,
    @WhenUtc   DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mat_act;

        UPDATE dbo.Materials
        SET    IsActive  = @IsActive,
               UpdatedAt = @WhenUtc,
               UpdatedBy = @UpdatedBy
        WHERE  Id = @Id AND IsActive <> @IsActive;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mat_act;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Materials_Update
    @Id                     INT,
    @MaterialName           NVARCHAR(200),
    @Description            NVARCHAR(500)  = NULL,
    @CategoryId             INT,
    @UomId                  INT,
    @SupplierId             INT            = NULL,
    @DefaultWarehouseId     INT            = NULL,
    @DestinationWarehouseId INT            = NULL,
    @DefaultBinId           INT            = NULL,
    @ExpiryDate             DATE           = NULL,
    @MaterialRoutingType    NVARCHAR(24)   = N'Normal',
    @BudgetRequired         BIT,
    @PackingRequired        BIT,
    @MasterMaterialSize     DECIMAL(18,4),
    @AllowSizeRounding      BIT            = 0,
    @FIFORequired           BIT,
    @StandardPrice          DECIMAL(18,2),
    @MinStockLevel          DECIMAL(18,4)  = NULL,
    @IsActive               BIT,
    @UpdatedAt              DATETIME2(3)   = NULL,
    @UpdatedBy              INT            = NULL,
    @RowVersion             VARBINARY(8)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mat_upd;

        UPDATE dbo.Materials
        SET    MaterialName           = @MaterialName,
               Description            = @Description,
               CategoryId             = @CategoryId,
               UomId                  = @UomId,
               SupplierId             = @SupplierId,
               DefaultWarehouseId     = @DefaultWarehouseId,
               DestinationWarehouseId = @DestinationWarehouseId,
               DefaultBinId           = @DefaultBinId,
               ExpiryDate             = @ExpiryDate,
               MaterialRoutingType    = ISNULL(NULLIF(@MaterialRoutingType, N''), N'Normal'),
               BudgetRequired         = @BudgetRequired,
               PackingRequired        = @PackingRequired,
               MasterMaterialSize     = @MasterMaterialSize,
               AllowSizeRounding      = @AllowSizeRounding,
               FIFORequired           = @FIFORequired,
               StandardPrice          = @StandardPrice,
               MinStockLevel          = @MinStockLevel,
               IsActive               = @IsActive,
               UpdatedAt              = @UpdatedAt,
               UpdatedBy              = @UpdatedBy
        WHERE  Id = @Id AND RowVersion = @RowVersion;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mat_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_ShortageReasons_GetByCode
    @Code NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, NameEn, NameVi, Scope, SortOrder, IsActive, CreatedAt
    FROM   dbo.ShortageReasons
    WHERE  Code = @Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_ShortageReasons_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, NameEn, NameVi, Scope, SortOrder, IsActive, CreatedAt
    FROM   dbo.ShortageReasons
    WHERE  Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_ShortageReasons_Insert
    @Code      NVARCHAR(16),
    @NameEn    NVARCHAR(128),
    @NameVi    NVARCHAR(128),
    @Scope     NVARCHAR(16),
    @SortOrder INT,
    @IsActive  BIT
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.ShortageReasons (Code, NameEn, NameVi, Scope, SortOrder, IsActive)
    OUTPUT INSERTED.Id
    VALUES (@Code, @NameEn, @NameVi, @Scope, @SortOrder, @IsActive);
END
GO

/* Combobox trên tablet: chỉ lý do đang bật và đúng phạm vi (Both luôn có). */
CREATE OR ALTER PROCEDURE dbo.usp_ShortageReasons_ListActive
    @Scope NVARCHAR(16) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, NameEn, NameVi, Scope, SortOrder, IsActive, CreatedAt
    FROM   dbo.ShortageReasons
    WHERE  IsActive = 1
      AND  (@Scope IS NULL OR Scope = @Scope OR Scope = N'Both')
    ORDER  BY SortOrder, Code;
END
GO

/* -------------------------------------------------------------------- 3. SPs */

CREATE OR ALTER PROCEDURE dbo.usp_ShortageReasons_ListAll
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, NameEn, NameVi, Scope, SortOrder, IsActive, CreatedAt
    FROM   dbo.ShortageReasons
    ORDER  BY SortOrder, Code;
END
GO

/* Mã kế tiếp SR-xx cho form Thêm mới. */
CREATE OR ALTER PROCEDURE dbo.usp_ShortageReasons_NextCode
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Next INT = ISNULL(
        (SELECT MAX(TRY_CONVERT(INT, SUBSTRING(Code, 4, 13)))
         FROM   dbo.ShortageReasons
         WHERE  Code LIKE N'SR-%'), 0) + 1;

    SELECT N'SR-' + RIGHT(N'00' + CONVERT(NVARCHAR(10), @Next), 2) AS Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_ShortageReasons_Update
    @Id        INT,
    @NameEn    NVARCHAR(128),
    @NameVi    NVARCHAR(128),
    @Scope     NVARCHAR(16),
    @SortOrder INT,
    @IsActive  BIT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.ShortageReasons
    SET    NameEn    = @NameEn,
           NameVi    = @NameVi,
           Scope     = @Scope,
           SortOrder = @SortOrder,
           IsActive  = @IsActive
    WHERE  Id = @Id;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Suppliers_GetByCode
    @Code NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, ContactName, Email, Phone, Address,
           IsActive, CreatedAt, CreatedBy, UpdatedAt, UpdatedBy, RowVersion
    FROM dbo.Suppliers
    WHERE Code = @Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Suppliers_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, ContactName, Email, Phone, Address,
           IsActive, CreatedAt, CreatedBy, UpdatedAt, UpdatedBy, RowVersion
    FROM dbo.Suppliers
    WHERE Id = @Id;
END
GO

/* =============================================================== SUPPLIERS == */

CREATE OR ALTER PROCEDURE dbo.usp_Suppliers_Insert
    @Code        NVARCHAR(32),
    @Name        NVARCHAR(200),
    @ContactName NVARCHAR(128) = NULL,
    @Email       NVARCHAR(256) = NULL,
    @Phone       NVARCHAR(32)  = NULL,
    @Address     NVARCHAR(500) = NULL,
    @IsActive    BIT,
    @CreatedAt   DATETIME2(3),
    @CreatedBy   INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_sup_ins;

        INSERT INTO dbo.Suppliers
            (Code, Name, ContactName, Email, Phone, Address, IsActive, CreatedAt, CreatedBy)
        VALUES
            (@Code, @Name, @ContactName, @Email, @Phone, @Address, @IsActive, @CreatedAt, @CreatedBy);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_sup_ins;
        THROW;
    END CATCH
END
GO

/* ======================================================== SUPPLIERS CRUD == */

CREATE OR ALTER PROCEDURE dbo.usp_Suppliers_Search
    @Code        NVARCHAR(200) = NULL,   -- cột Supplier Code
    @Name        NVARCHAR(200) = NULL,   -- cột Supplier Name
    @ContactName NVARCHAR(200) = NULL,   -- cột Contact Person
    @Email       NVARCHAR(200) = NULL,   -- cột Email
    @Phone       NVARCHAR(200) = NULL,   -- cột Phone
    @IsActive BIT           = NULL,
    @SortBy   NVARCHAR(64)  = NULL,
    @SortDesc BIT           = 0,
    @Offset   INT           = 0,
    @PageSize INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    /* Mỗi cột một tham số thay cho một ô tìm kiếm gộp: ô gộp OR qua mọi cột
       nên quét toàn bảng, còn các tham số này AND với nhau. */
    DECLARE @CodeLike    NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Code)),        N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Code))        + N'%' END;
    DECLARE @NameLike    NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Name)),        N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Name))        + N'%' END;
    DECLARE @ContactLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@ContactName)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@ContactName)) + N'%' END;
    DECLARE @EmailLike   NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Email)),       N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Email))       + N'%' END;
    DECLARE @PhoneLike   NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Phone)),       N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Phone))       + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'code', N'name', N'contactname', N'createdat')
        SET @SortKey = N'code';

    SELECT COUNT(1)
    FROM dbo.Suppliers s
    WHERE (@CodeLike    IS NULL OR s.Code        LIKE @CodeLike)
      AND (@NameLike    IS NULL OR s.Name        LIKE @NameLike)
      AND (@ContactLike IS NULL OR s.ContactName LIKE @ContactLike)
      AND (@EmailLike   IS NULL OR s.Email       LIKE @EmailLike)
      AND (@PhoneLike   IS NULL OR s.Phone       LIKE @PhoneLike)
      AND (@IsActive    IS NULL OR s.IsActive = @IsActive);

    SELECT s.Id, s.Code, s.Name, s.ContactName, s.Email, s.Phone, s.Address,
           s.IsActive, s.CreatedAt, s.CreatedBy, s.UpdatedAt, s.UpdatedBy, s.RowVersion
    FROM dbo.Suppliers s
    WHERE (@CodeLike    IS NULL OR s.Code        LIKE @CodeLike)
      AND (@NameLike    IS NULL OR s.Name        LIKE @NameLike)
      AND (@ContactLike IS NULL OR s.ContactName LIKE @ContactLike)
      AND (@EmailLike   IS NULL OR s.Email       LIKE @EmailLike)
      AND (@PhoneLike   IS NULL OR s.Phone       LIKE @PhoneLike)
      AND (@IsActive    IS NULL OR s.IsActive = @IsActive)
    ORDER BY
        CASE WHEN @SortKey = N'code'        AND @SortDesc = 0 THEN s.Code        END ASC,
        CASE WHEN @SortKey = N'code'        AND @SortDesc = 1 THEN s.Code        END DESC,
        CASE WHEN @SortKey = N'name'        AND @SortDesc = 0 THEN s.Name        END ASC,
        CASE WHEN @SortKey = N'name'        AND @SortDesc = 1 THEN s.Name        END DESC,
        CASE WHEN @SortKey = N'contactname' AND @SortDesc = 0 THEN s.ContactName END ASC,
        CASE WHEN @SortKey = N'contactname' AND @SortDesc = 1 THEN s.ContactName END DESC,
        CASE WHEN @SortKey = N'createdat'   AND @SortDesc = 0 THEN s.CreatedAt   END ASC,
        CASE WHEN @SortKey = N'createdat'   AND @SortDesc = 1 THEN s.CreatedAt   END DESC,
        s.Code ASC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Suppliers_SetActive
    @Id        INT,
    @IsActive  BIT,
    @UpdatedAt DATETIME2(3),
    @UpdatedBy INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_sup_act;

        UPDATE dbo.Suppliers
        SET    IsActive  = @IsActive,
               UpdatedAt = @UpdatedAt,
               UpdatedBy = @UpdatedBy
        WHERE  Id = @Id AND IsActive <> @IsActive;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_sup_act;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Suppliers_Update
    @Id          INT,
    @Name        NVARCHAR(200),
    @ContactName NVARCHAR(128) = NULL,
    @Email       NVARCHAR(256) = NULL,
    @Phone       NVARCHAR(32)  = NULL,
    @Address     NVARCHAR(500) = NULL,
    @IsActive    BIT,
    @UpdatedAt   DATETIME2(3),
    @UpdatedBy   INT           = NULL,
    @RowVersion  VARBINARY(8)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_sup_upd;

        UPDATE dbo.Suppliers
        SET    Name        = @Name,
               ContactName = @ContactName,
               Email       = @Email,
               Phone       = @Phone,
               Address     = @Address,
               IsActive    = @IsActive,
               UpdatedAt   = @UpdatedAt,
               UpdatedBy   = @UpdatedBy
        WHERE  Id = @Id AND RowVersion = @RowVersion;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_sup_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_UnitsOfMeasure_GetByCode
    @Code NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, Name, DecimalPlaces, IsActive
    FROM dbo.UnitsOfMeasure
    WHERE Code = @Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_UnitsOfMeasure_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT u.Id, u.Code, u.Name, u.DecimalPlaces, u.IsActive,
           COUNT(m.Id) AS MaterialCount
    FROM dbo.UnitsOfMeasure u
    LEFT JOIN dbo.Materials m ON m.UomId = u.Id
    WHERE u.Id = @Id
    GROUP BY u.Id, u.Code, u.Name, u.DecimalPlaces, u.IsActive;
END
GO

/* ======================================================== UNITS OF MEASURE == */

CREATE OR ALTER PROCEDURE dbo.usp_UnitsOfMeasure_Insert
    @Code          NVARCHAR(16),
    @Name          NVARCHAR(64),
    @DecimalPlaces TINYINT,
    @IsActive      BIT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_uom_ins;

        INSERT INTO dbo.UnitsOfMeasure (Code, Name, DecimalPlaces, IsActive)
        VALUES (@Code, @Name, @DecimalPlaces, @IsActive);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_uom_ins;
        THROW;
    END CATCH
END
GO

/* ================================================== UNITS OF MEASURE CRUD == */

CREATE OR ALTER PROCEDURE dbo.usp_UnitsOfMeasure_ListAll
AS
BEGIN
    SET NOCOUNT ON;

    SELECT u.Id, u.Code, u.Name, u.DecimalPlaces, u.IsActive,
           COUNT(m.Id) AS MaterialCount
    FROM dbo.UnitsOfMeasure u
    LEFT JOIN dbo.Materials m ON m.UomId = u.Id
    GROUP BY u.Id, u.Code, u.Name, u.DecimalPlaces, u.IsActive
    ORDER BY u.Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_UnitsOfMeasure_Update
    @Id            INT,
    @Name          NVARCHAR(64),
    @DecimalPlaces TINYINT,
    @IsActive      BIT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_uom_upd;

        UPDATE dbo.UnitsOfMeasure
        SET    Name          = @Name,
               DecimalPlaces = @DecimalPlaces,
               IsActive      = @IsActive
        WHERE  Id = @Id;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_uom_upd;
        THROW;
    END CATCH
END
GO

/* ------------------------------------------ 4. Update Bin Stored Procs ----- */
CREATE OR ALTER PROCEDURE dbo.usp_WarehouseBins_GetByWarehouse
    @WarehouseId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT b.Id,
           b.WarehouseId,
           w.Code AS WarehouseCode,
           b.Code,
           b.Name,
           b.ZoneCode,
           b.RackCode,
           b.ShelfLevel,
           b.BinPurpose,
           b.IsActive,
           b.CreatedAt,
           b.CreatedBy,
           b.UpdatedAt,
           b.UpdatedBy,
           b.RowVersion
    FROM   dbo.WarehouseBins b
    JOIN   dbo.Warehouses w ON w.Id = b.WarehouseId
    WHERE  b.WarehouseId = @WarehouseId
    ORDER BY
        CASE b.BinPurpose
            WHEN N'Receiving'  THEN 1
            WHEN N'Quarantine' THEN 2
            WHEN N'Storage'    THEN 3
            WHEN N'Dispatch'   THEN 4
            WHEN N'NG_Scrap'   THEN 5
            ELSE 9
        END,
        ISNULL(b.ZoneCode, N''),
        ISNULL(b.RackCode, N''),
        ISNULL(b.ShelfLevel, N''),
        b.Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_WarehouseBins_Insert
    @WarehouseId INT,
    @Code        NVARCHAR(32),
    @Name        NVARCHAR(128) = NULL,
    @ZoneCode    NVARCHAR(32)  = NULL,
    @RackCode    NVARCHAR(32)  = NULL,
    @ShelfLevel  NVARCHAR(16)  = NULL,
    @BinPurpose  NVARCHAR(24)  = N'Storage',
    @IsActive    BIT           = 1,
    @CreatedAt   DATETIME2(3)  = NULL,
    @CreatedBy   INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.WarehouseBins
        (WarehouseId, Code, Name, ZoneCode, RackCode, ShelfLevel, BinPurpose, IsActive, CreatedAt, CreatedBy)
    VALUES
        (@WarehouseId, @Code, @Name,
         COALESCE(NULLIF(LTRIM(RTRIM(@ZoneCode)), N''), N'Z-MAIN'),
         NULLIF(LTRIM(RTRIM(@RackCode)), N''),
         NULLIF(LTRIM(RTRIM(@ShelfLevel)), N''),
         COALESCE(NULLIF(LTRIM(RTRIM(@BinPurpose)), N''), N'Storage'),
         @IsActive,
         COALESCE(@CreatedAt, SYSUTCDATETIME()),
         @CreatedBy);

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Warehouses_GetByCode
    @Code NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT w.Id, w.Code, w.Name, w.WarehouseType, w.Description, w.IsActive,
           w.CreatedAt, w.CreatedBy, w.UpdatedAt, w.UpdatedBy, w.RowVersion
    FROM dbo.Warehouses w
    WHERE w.Code = @Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Warehouses_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT w.Id, w.Code, w.Name, w.WarehouseType, w.Description, w.IsActive,
           w.CreatedAt, w.CreatedBy, w.UpdatedAt, w.UpdatedBy, w.RowVersion
    FROM dbo.Warehouses w
    WHERE w.Id = @Id;
END
GO

/* ====================================================== WAREHOUSES & BINS == */

CREATE OR ALTER PROCEDURE dbo.usp_Warehouses_Insert
    @Code          NVARCHAR(32),
    @Name          NVARCHAR(128),
    @WarehouseType NVARCHAR(32),
    @Description   NVARCHAR(256) = NULL,
    @IsActive      BIT,
    @CreatedAt     DATETIME2(3),
    @CreatedBy     INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_wh_ins;

        INSERT INTO dbo.Warehouses (Code, Name, WarehouseType, Description, IsActive, CreatedAt, CreatedBy)
        VALUES (@Code, @Name, @WarehouseType, @Description, @IsActive, @CreatedAt, @CreatedBy);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_wh_ins;
        THROW;
    END CATCH
END
GO

/* ==================================================== WAREHOUSES & BINS == */

CREATE OR ALTER PROCEDURE dbo.usp_Warehouses_Search
    @Search   NVARCHAR(200) = NULL,
    @IsActive BIT           = NULL,
    @SortBy   NVARCHAR(64)  = NULL,
    @SortDesc BIT           = 0,
    @Offset   INT           = 0,
    @PageSize INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Trimmed NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Like    NVARCHAR(204) = CASE WHEN @Trimmed IS NULL THEN NULL ELSE N'%' + @Trimmed + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'code', N'name', N'warehousetype')
        SET @SortKey = N'code';

    SELECT COUNT(1)
    FROM dbo.Warehouses w
    WHERE (@Trimmed  IS NULL OR w.Code LIKE @Like OR w.Name LIKE @Like)
      AND (@IsActive IS NULL OR w.IsActive = @IsActive);

    SELECT w.Id, w.Code, w.Name, w.WarehouseType, w.Description, w.IsActive,
           w.CreatedAt, w.CreatedBy, w.UpdatedAt, w.UpdatedBy, w.RowVersion
    FROM dbo.Warehouses w
    WHERE (@Trimmed  IS NULL OR w.Code LIKE @Like OR w.Name LIKE @Like)
      AND (@IsActive IS NULL OR w.IsActive = @IsActive)
    ORDER BY
        CASE WHEN @SortKey = N'code'          AND @SortDesc = 0 THEN w.Code          END ASC,
        CASE WHEN @SortKey = N'code'          AND @SortDesc = 1 THEN w.Code          END DESC,
        CASE WHEN @SortKey = N'name'          AND @SortDesc = 0 THEN w.Name          END ASC,
        CASE WHEN @SortKey = N'name'          AND @SortDesc = 1 THEN w.Name          END DESC,
        CASE WHEN @SortKey = N'warehousetype' AND @SortDesc = 0 THEN w.WarehouseType END ASC,
        CASE WHEN @SortKey = N'warehousetype' AND @SortDesc = 1 THEN w.WarehouseType END DESC,
        w.Code ASC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Warehouses_Update
    @Id            INT,
    @Name          NVARCHAR(128),
    @WarehouseType NVARCHAR(32),
    @Description   NVARCHAR(256) = NULL,
    @IsActive      BIT,
    @UpdatedAt     DATETIME2(3)  = NULL,
    @UpdatedBy     INT           = NULL,
    @RowVersion    VARBINARY(8)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_wh_upd;

        UPDATE dbo.Warehouses
        SET    Name          = @Name,
               WarehouseType = @WarehouseType,
               Description   = @Description,
               IsActive      = @IsActive,
               UpdatedAt     = @UpdatedAt,
               UpdatedBy     = @UpdatedBy
        WHERE  Id = @Id AND RowVersion = @RowVersion;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_wh_upd;
        THROW;
    END CATCH
END
GO

