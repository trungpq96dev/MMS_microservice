/* Nhap Excel danh muc: bang tam + MERGE. O trong cua vat tu = NULL = giu gia tri dang co. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.MasterImportBatches', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MasterImportBatches
    (
        ImportBatchId    UNIQUEIDENTIFIER NOT NULL,
        EntityName       NVARCHAR(32)     NOT NULL,
        TotalRows        INT              NOT NULL,
        CreatedCount     INT              NOT NULL,
        UpdatedCount     INT              NOT NULL,
        FailedCount      INT              NOT NULL,
        AffectedRows     INT              NOT NULL,
        ImportedByUserId INT              NULL,
        MergedAt         DATETIME2(3)     NOT NULL CONSTRAINT DF_MasterImportBatches_MergedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_MasterImportBatches PRIMARY KEY CLUSTERED (ImportBatchId)
    );
END
GO

IF OBJECT_ID('dbo.Stg_MasterMaterials', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stg_MasterMaterials
    (
        Id                       BIGINT           IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ImportBatchId            UNIQUEIDENTIFIER NOT NULL,
        RowNumber                INT              NOT NULL,
        MaterialCode             NVARCHAR(32)     NULL,
        MaterialName             NVARCHAR(200)    NULL,
        Description              NVARCHAR(500)    NULL,
        CategoryCode             NVARCHAR(32)     NULL,
        UomCode                  NVARCHAR(16)     NULL,
        SupplierCode             NVARCHAR(32)     NULL,
        DefaultWarehouseCode     NVARCHAR(32)     NULL,
        DestinationWarehouseCode NVARCHAR(32)     NULL,
        DefaultBinCode           NVARCHAR(32)     NULL,
        ExpiryDate               DATE             NULL,
        BudgetRequired           BIT              NULL,
        PackingRequired          BIT              NULL,
        MasterMaterialSize       DECIMAL(18,4)    NULL,
        AllowSizeRounding        BIT              NULL,
        FIFORequired             BIT              NULL,
        StandardPrice            DECIMAL(18,2)    NULL,
        MinStockLevel            DECIMAL(18,4)    NULL,
        IsActive                 BIT              NULL,
        IsValid                  BIT              NOT NULL DEFAULT (1),
        ErrorMessage             NVARCHAR(500)    NULL
    );
    CREATE INDEX IX_Stg_MasterMaterials_Batch ON dbo.Stg_MasterMaterials (ImportBatchId, RowNumber);
END
GO

IF OBJECT_ID('dbo.Stg_MasterCategories', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stg_MasterCategories
    (
        Id            BIGINT           IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ImportBatchId UNIQUEIDENTIFIER NOT NULL,
        RowNumber     INT              NOT NULL,
        Code          NVARCHAR(32)     NULL,
        Name          NVARCHAR(128)    NULL,
        IsActive      BIT              NOT NULL DEFAULT (1),
        IsValid       BIT              NOT NULL DEFAULT (1),
        ErrorMessage  NVARCHAR(500)    NULL
    );
    CREATE INDEX IX_Stg_MasterCategories_Batch ON dbo.Stg_MasterCategories (ImportBatchId, RowNumber);
END
GO

IF OBJECT_ID('dbo.Stg_MasterUnitsOfMeasure', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stg_MasterUnitsOfMeasure
    (
        Id            BIGINT           IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ImportBatchId UNIQUEIDENTIFIER NOT NULL,
        RowNumber     INT              NOT NULL,
        Code          NVARCHAR(16)     NULL,
        Name          NVARCHAR(64)     NULL,
        DecimalPlaces TINYINT          NOT NULL DEFAULT (0),
        IsActive      BIT              NOT NULL DEFAULT (1),
        IsValid       BIT              NOT NULL DEFAULT (1),
        ErrorMessage  NVARCHAR(500)    NULL
    );
    CREATE INDEX IX_Stg_MasterUnitsOfMeasure_Batch ON dbo.Stg_MasterUnitsOfMeasure (ImportBatchId, RowNumber);
END
GO

IF OBJECT_ID('dbo.Stg_MasterSuppliers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stg_MasterSuppliers
    (
        Id            BIGINT           IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ImportBatchId UNIQUEIDENTIFIER NOT NULL,
        RowNumber     INT              NOT NULL,
        Code          NVARCHAR(32)     NULL,
        Name          NVARCHAR(200)    NULL,
        ContactName   NVARCHAR(128)    NULL,
        Email         NVARCHAR(256)    NULL,
        Phone         NVARCHAR(32)     NULL,
        Address       NVARCHAR(500)    NULL,
        IsActive      BIT              NOT NULL DEFAULT (1),
        IsValid       BIT              NOT NULL DEFAULT (1),
        ErrorMessage  NVARCHAR(500)    NULL
    );
    CREATE INDEX IX_Stg_MasterSuppliers_Batch ON dbo.Stg_MasterSuppliers (ImportBatchId, RowNumber);
END
GO

IF OBJECT_ID('dbo.Stg_MasterWarehouses', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stg_MasterWarehouses
    (
        Id            BIGINT           IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ImportBatchId UNIQUEIDENTIFIER NOT NULL,
        RowNumber     INT              NOT NULL,
        Code          NVARCHAR(32)     NULL,
        Name          NVARCHAR(128)    NULL,
        WarehouseType NVARCHAR(32)     NULL,
        Description   NVARCHAR(256)    NULL,
        IsActive      BIT              NOT NULL DEFAULT (1),
        IsValid       BIT              NOT NULL DEFAULT (1),
        ErrorMessage  NVARCHAR(500)    NULL
    );
    CREATE INDEX IX_Stg_MasterWarehouses_Batch ON dbo.Stg_MasterWarehouses (ImportBatchId, RowNumber);
END
GO

IF OBJECT_ID('dbo.Stg_MasterDepartments', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stg_MasterDepartments
    (
        Id              BIGINT           IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ImportBatchId   UNIQUEIDENTIFIER NOT NULL,
        RowNumber       INT              NOT NULL,
        Code            NVARCHAR(32)     NULL,
        Name            NVARCHAR(128)    NULL,
        ManagerUserName NVARCHAR(64)     NULL,
        IsActive        BIT              NOT NULL DEFAULT (1),
        IsValid         BIT              NOT NULL DEFAULT (1),
        ErrorMessage    NVARCHAR(500)    NULL
    );
    CREATE INDEX IX_Stg_MasterDepartments_Batch ON dbo.Stg_MasterDepartments (ImportBatchId, RowNumber);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MasterImport_MergeMaterials
    @ImportBatchId UNIQUEIDENTIFIER,
    @ActorUserId   INT = NULL,
    @WhenUtc       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @TotalRows INT = 0, @CreatedCount INT = 0, @UpdatedCount INT = 0, @FailedCount INT = 0;
    DECLARE @Actions TABLE (ActionName NVARCHAR(16) NOT NULL);
    DECLARE @Errors  TABLE (RowNumber INT NOT NULL, [Key] NVARCHAR(64) NULL, [Message] NVARCHAR(500) NOT NULL);

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mrg_mat;

        SELECT @TotalRows = COUNT(1) FROM dbo.Stg_MasterMaterials WHERE ImportBatchId = @ImportBatchId;

        -- Validate khóa ngoại trên bảng tạm
        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Không tìm thấy CategoryCode ''' + ISNULL(s.CategoryCode, N'') + N'''.'
        FROM   dbo.Stg_MasterMaterials s
        LEFT JOIN dbo.MaterialCategories c ON c.Code = s.CategoryCode
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1 AND c.Id IS NULL;

        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Không tìm thấy UomCode ''' + ISNULL(s.UomCode, N'') + N'''.'
        FROM   dbo.Stg_MasterMaterials s
        LEFT JOIN dbo.UnitsOfMeasure u ON u.Code = s.UomCode
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1 AND u.Id IS NULL;

        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Không tìm thấy SupplierCode ''' + s.SupplierCode + N'''.'
        FROM   dbo.Stg_MasterMaterials s
        LEFT JOIN dbo.Suppliers sup ON sup.Code = s.SupplierCode
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
          AND  NULLIF(LTRIM(RTRIM(s.SupplierCode)), N'') IS NOT NULL AND sup.Id IS NULL;

        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Không tìm thấy Kho mặc định ''' + s.DefaultWarehouseCode + N'''.'
        FROM   dbo.Stg_MasterMaterials s
        LEFT JOIN dbo.Warehouses w ON w.Code = s.DefaultWarehouseCode
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
          AND  NULLIF(LTRIM(RTRIM(s.DefaultWarehouseCode)), N'') IS NOT NULL AND w.Id IS NULL;

        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Không tìm thấy Kho đích ''' + s.DestinationWarehouseCode + N'''.'
        FROM   dbo.Stg_MasterMaterials s
        LEFT JOIN dbo.Warehouses w ON w.Code = s.DestinationWarehouseCode
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
          AND  NULLIF(LTRIM(RTRIM(s.DestinationWarehouseCode)), N'') IS NOT NULL AND w.Id IS NULL;

        /* Bin phải tồn tại VÀ thuộc đúng kho mặc định của chính dòng ấy. Một
           bin đúng mã nhưng ở kho khác là lỗi khó thấy nhất: hàng được chỉ về
           một vị trí có thật, chỉ là ở sai nhà. Dòng không gửi
           DefaultWarehouseCode thì lấy kho đang có của vật tư làm chuẩn. */
        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'DefaultBinCode ''' + s.DefaultBinCode
                                + N''' không thuộc kho mặc định của vật tư.'
        FROM   dbo.Stg_MasterMaterials s
        LEFT JOIN dbo.Materials  m  ON m.MaterialCode       = s.MaterialCode
        LEFT JOIN dbo.Warehouses dw ON dw.Code              = NULLIF(LTRIM(RTRIM(s.DefaultWarehouseCode)), N'')
        LEFT JOIN dbo.WarehouseBins b
               ON b.Code        = NULLIF(LTRIM(RTRIM(s.DefaultBinCode)), N'')
              AND b.WarehouseId = COALESCE(dw.Id, m.DefaultWarehouseId)
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
          AND  NULLIF(LTRIM(RTRIM(s.DefaultBinCode)), N'') IS NOT NULL
          AND  b.Id IS NULL;

        -- MERGE vào dbo.Materials (khử trùng theo MaterialCode, lấy dòng mới nhất trong file)
        ;WITH Dedup AS (
            SELECT s.*,
                   ROW_NUMBER() OVER (PARTITION BY s.MaterialCode ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterMaterials s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        ),
        Src AS (
            SELECT d.MaterialCode, d.MaterialName, d.Description,
                   c.Id    AS CategoryId,
                   u.Id    AS UomId,
                   sup.Id  AS SupplierId,
                   dw.Id   AS DefaultWarehouseId,
                   dstw.Id AS DestinationWarehouseId,
                   bin.Id  AS DefaultBinId,
                   d.ExpiryDate,
                   d.BudgetRequired, d.PackingRequired, d.MasterMaterialSize,
                   d.AllowSizeRounding, d.FIFORequired, d.StandardPrice,
                   d.MinStockLevel, d.IsActive
            FROM Dedup d
            JOIN      dbo.MaterialCategories c    ON c.Code    = d.CategoryCode
            JOIN      dbo.UnitsOfMeasure     u    ON u.Code    = d.UomCode
            LEFT JOIN dbo.Suppliers          sup  ON sup.Code  = NULLIF(LTRIM(RTRIM(d.SupplierCode)), N'')
            LEFT JOIN dbo.Warehouses         dw   ON dw.Code   = NULLIF(LTRIM(RTRIM(d.DefaultWarehouseCode)), N'')
            LEFT JOIN dbo.Warehouses         dstw ON dstw.Code = NULLIF(LTRIM(RTRIM(d.DestinationWarehouseCode)), N'')
            LEFT JOIN dbo.WarehouseBins      bin  ON bin.Code  = NULLIF(LTRIM(RTRIM(d.DefaultBinCode)), N'')
                                                 AND bin.WarehouseId = dw.Id
            WHERE d.rn = 1
        )
        MERGE dbo.Materials AS tgt
        USING Src AS src
           ON tgt.MaterialCode = src.MaterialCode
        WHEN MATCHED THEN
            /* COALESCE khắp nơi: ô người dùng không gửi thì giữ nguyên cái
               đang có. Mã vật tư, tên, nhóm và ĐVT vẫn bắt buộc nên không cần. */
            UPDATE SET
                tgt.MaterialName           = src.MaterialName,
                tgt.Description            = COALESCE(src.Description, tgt.Description),
                tgt.CategoryId             = src.CategoryId,
                tgt.UomId                  = src.UomId,
                tgt.SupplierId             = COALESCE(src.SupplierId, tgt.SupplierId),
                tgt.DefaultWarehouseId     = COALESCE(src.DefaultWarehouseId, tgt.DefaultWarehouseId),
                tgt.DestinationWarehouseId = COALESCE(src.DestinationWarehouseId, tgt.DestinationWarehouseId),
                tgt.DefaultBinId           = COALESCE(src.DefaultBinId, tgt.DefaultBinId),
                tgt.ExpiryDate             = COALESCE(src.ExpiryDate, tgt.ExpiryDate),
                tgt.BudgetRequired         = COALESCE(src.BudgetRequired, tgt.BudgetRequired),
                tgt.PackingRequired        = COALESCE(src.PackingRequired, tgt.PackingRequired),
                tgt.MasterMaterialSize     = COALESCE(src.MasterMaterialSize, tgt.MasterMaterialSize),
                tgt.AllowSizeRounding      = COALESCE(src.AllowSizeRounding, tgt.AllowSizeRounding),
                tgt.FIFORequired           = COALESCE(src.FIFORequired, tgt.FIFORequired),
                tgt.StandardPrice          = COALESCE(src.StandardPrice, tgt.StandardPrice),
                tgt.MinStockLevel          = COALESCE(src.MinStockLevel, tgt.MinStockLevel),
                tgt.IsActive               = COALESCE(src.IsActive, tgt.IsActive),
                tgt.UpdatedAt              = @WhenUtc,
                tgt.UpdatedBy              = @ActorUserId
        WHEN NOT MATCHED BY TARGET THEN
            /* Tạo mới mới là lúc dùng mặc định: chưa có gì để giữ. */
            INSERT (MaterialCode, MaterialName, Description, CategoryId, UomId, SupplierId,
                    DefaultWarehouseId, DestinationWarehouseId, DefaultBinId, ExpiryDate,
                    BudgetRequired, PackingRequired,
                    MasterMaterialSize, AllowSizeRounding, FIFORequired, StandardPrice, MinStockLevel,
                    IsActive, CreatedAt, CreatedBy)
            VALUES (src.MaterialCode, src.MaterialName, src.Description, src.CategoryId, src.UomId, src.SupplierId,
                    src.DefaultWarehouseId, src.DestinationWarehouseId, src.DefaultBinId, src.ExpiryDate,
                    ISNULL(src.BudgetRequired, 1), ISNULL(src.PackingRequired, 1),
                    ISNULL(src.MasterMaterialSize, 1), ISNULL(src.AllowSizeRounding, 0),
                    ISNULL(src.FIFORequired, 1), ISNULL(src.StandardPrice, 0), src.MinStockLevel,
                    ISNULL(src.IsActive, 1), @WhenUtc, @ActorUserId)
        OUTPUT $action INTO @Actions(ActionName);

        SELECT @CreatedCount = ISNULL(SUM(CASE WHEN ActionName = N'INSERT' THEN 1 ELSE 0 END), 0),
               @UpdatedCount = ISNULL(SUM(CASE WHEN ActionName = N'UPDATE' THEN 1 ELSE 0 END), 0)
        FROM @Actions;

        INSERT INTO @Errors (RowNumber, [Key], [Message])
        SELECT RowNumber, MaterialCode, ISNULL(ErrorMessage, N'Dữ liệu không hợp lệ.')
        FROM dbo.Stg_MasterMaterials
        WHERE ImportBatchId = @ImportBatchId AND IsValid = 0
        ORDER BY RowNumber;

        SELECT @FailedCount = COUNT(1) FROM @Errors;

        INSERT INTO dbo.MasterImportBatches
            (ImportBatchId, EntityName, TotalRows, CreatedCount, UpdatedCount, FailedCount, AffectedRows, ImportedByUserId, MergedAt)
        VALUES
            (@ImportBatchId, N'materials', @TotalRows, @CreatedCount, @UpdatedCount, @FailedCount,
             @CreatedCount + @UpdatedCount, @ActorUserId, @WhenUtc);

        DELETE FROM dbo.Stg_MasterMaterials WHERE ImportBatchId = @ImportBatchId;

        IF @TranCount = 0 COMMIT TRANSACTION;

        SELECT @ImportBatchId AS ImportBatchId, @TotalRows AS TotalRows,
               @CreatedCount AS CreatedCount, @UpdatedCount AS UpdatedCount,
               @FailedCount AS FailedCount, (@CreatedCount + @UpdatedCount) AS AffectedRows;
        SELECT RowNumber, [Key], [Message] FROM @Errors ORDER BY RowNumber;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mrg_mat;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MasterImport_MergeCategories
    @ImportBatchId UNIQUEIDENTIFIER,
    @ActorUserId   INT = NULL,
    @WhenUtc       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @TotalRows INT = 0, @CreatedCount INT = 0, @UpdatedCount INT = 0, @FailedCount INT = 0;
    DECLARE @Actions TABLE (ActionName NVARCHAR(16) NOT NULL);
    DECLARE @Errors  TABLE (RowNumber INT NOT NULL, [Key] NVARCHAR(64) NULL, [Message] NVARCHAR(500) NOT NULL);

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mrg_cat;

        SELECT @TotalRows = COUNT(1) FROM dbo.Stg_MasterCategories WHERE ImportBatchId = @ImportBatchId;

        ;WITH Dedup AS (
            SELECT s.*, ROW_NUMBER() OVER (PARTITION BY s.Code ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterCategories s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        )
        MERGE dbo.MaterialCategories AS tgt
        USING (SELECT Code, Name, IsActive FROM Dedup WHERE rn = 1) AS src
           ON tgt.Code = src.Code
        WHEN MATCHED THEN
            UPDATE SET tgt.Name = src.Name, tgt.IsActive = src.IsActive
        WHEN NOT MATCHED BY TARGET THEN
            INSERT (Code, Name, IsActive, CreatedAt)
            VALUES (src.Code, src.Name, src.IsActive, @WhenUtc)
        OUTPUT $action INTO @Actions(ActionName);

        SELECT @CreatedCount = ISNULL(SUM(CASE WHEN ActionName = N'INSERT' THEN 1 ELSE 0 END), 0),
               @UpdatedCount = ISNULL(SUM(CASE WHEN ActionName = N'UPDATE' THEN 1 ELSE 0 END), 0)
        FROM @Actions;

        INSERT INTO @Errors (RowNumber, [Key], [Message])
        SELECT RowNumber, Code, ISNULL(ErrorMessage, N'Dữ liệu không hợp lệ.')
        FROM dbo.Stg_MasterCategories
        WHERE ImportBatchId = @ImportBatchId AND IsValid = 0
        ORDER BY RowNumber;

        SELECT @FailedCount = COUNT(1) FROM @Errors;

        INSERT INTO dbo.MasterImportBatches
            (ImportBatchId, EntityName, TotalRows, CreatedCount, UpdatedCount, FailedCount, AffectedRows, ImportedByUserId, MergedAt)
        VALUES
            (@ImportBatchId, N'categories', @TotalRows, @CreatedCount, @UpdatedCount, @FailedCount,
             @CreatedCount + @UpdatedCount, @ActorUserId, @WhenUtc);

        DELETE FROM dbo.Stg_MasterCategories WHERE ImportBatchId = @ImportBatchId;

        IF @TranCount = 0 COMMIT TRANSACTION;

        SELECT @ImportBatchId AS ImportBatchId, @TotalRows AS TotalRows,
               @CreatedCount AS CreatedCount, @UpdatedCount AS UpdatedCount,
               @FailedCount AS FailedCount, (@CreatedCount + @UpdatedCount) AS AffectedRows;
        SELECT RowNumber, [Key], [Message] FROM @Errors ORDER BY RowNumber;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mrg_cat;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MasterImport_MergeUnitsOfMeasure
    @ImportBatchId UNIQUEIDENTIFIER,
    @ActorUserId   INT = NULL,
    @WhenUtc       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @TotalRows INT = 0, @CreatedCount INT = 0, @UpdatedCount INT = 0, @FailedCount INT = 0;
    DECLARE @Actions TABLE (ActionName NVARCHAR(16) NOT NULL);
    DECLARE @Errors  TABLE (RowNumber INT NOT NULL, [Key] NVARCHAR(64) NULL, [Message] NVARCHAR(500) NOT NULL);

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mrg_uom;

        SELECT @TotalRows = COUNT(1) FROM dbo.Stg_MasterUnitsOfMeasure WHERE ImportBatchId = @ImportBatchId;

        ;WITH Dedup AS (
            SELECT s.*, ROW_NUMBER() OVER (PARTITION BY s.Code ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterUnitsOfMeasure s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        )
        MERGE dbo.UnitsOfMeasure AS tgt
        USING (SELECT Code, Name, DecimalPlaces, IsActive FROM Dedup WHERE rn = 1) AS src
           ON tgt.Code = src.Code
        WHEN MATCHED THEN
            UPDATE SET tgt.Name = src.Name, tgt.DecimalPlaces = src.DecimalPlaces, tgt.IsActive = src.IsActive
        WHEN NOT MATCHED BY TARGET THEN
            INSERT (Code, Name, DecimalPlaces, IsActive)
            VALUES (src.Code, src.Name, src.DecimalPlaces, src.IsActive)
        OUTPUT $action INTO @Actions(ActionName);

        SELECT @CreatedCount = ISNULL(SUM(CASE WHEN ActionName = N'INSERT' THEN 1 ELSE 0 END), 0),
               @UpdatedCount = ISNULL(SUM(CASE WHEN ActionName = N'UPDATE' THEN 1 ELSE 0 END), 0)
        FROM @Actions;

        INSERT INTO @Errors (RowNumber, [Key], [Message])
        SELECT RowNumber, Code, ISNULL(ErrorMessage, N'Dữ liệu không hợp lệ.')
        FROM dbo.Stg_MasterUnitsOfMeasure
        WHERE ImportBatchId = @ImportBatchId AND IsValid = 0
        ORDER BY RowNumber;

        SELECT @FailedCount = COUNT(1) FROM @Errors;

        INSERT INTO dbo.MasterImportBatches
            (ImportBatchId, EntityName, TotalRows, CreatedCount, UpdatedCount, FailedCount, AffectedRows, ImportedByUserId, MergedAt)
        VALUES
            (@ImportBatchId, N'uoms', @TotalRows, @CreatedCount, @UpdatedCount, @FailedCount,
             @CreatedCount + @UpdatedCount, @ActorUserId, @WhenUtc);

        DELETE FROM dbo.Stg_MasterUnitsOfMeasure WHERE ImportBatchId = @ImportBatchId;

        IF @TranCount = 0 COMMIT TRANSACTION;

        SELECT @ImportBatchId AS ImportBatchId, @TotalRows AS TotalRows,
               @CreatedCount AS CreatedCount, @UpdatedCount AS UpdatedCount,
               @FailedCount AS FailedCount, (@CreatedCount + @UpdatedCount) AS AffectedRows;
        SELECT RowNumber, [Key], [Message] FROM @Errors ORDER BY RowNumber;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mrg_uom;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MasterImport_MergeSuppliers
    @ImportBatchId UNIQUEIDENTIFIER,
    @ActorUserId   INT = NULL,
    @WhenUtc       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @TotalRows INT = 0, @CreatedCount INT = 0, @UpdatedCount INT = 0, @FailedCount INT = 0;
    DECLARE @Actions TABLE (ActionName NVARCHAR(16) NOT NULL);
    DECLARE @Errors  TABLE (RowNumber INT NOT NULL, [Key] NVARCHAR(64) NULL, [Message] NVARCHAR(500) NOT NULL);

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mrg_sup;

        SELECT @TotalRows = COUNT(1) FROM dbo.Stg_MasterSuppliers WHERE ImportBatchId = @ImportBatchId;

        ;WITH Dedup AS (
            SELECT s.*, ROW_NUMBER() OVER (PARTITION BY s.Code ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterSuppliers s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        )
        MERGE dbo.Suppliers AS tgt
        USING (SELECT Code, Name, ContactName, Email, Phone, Address, IsActive FROM Dedup WHERE rn = 1) AS src
           ON tgt.Code = src.Code
        WHEN MATCHED THEN
            UPDATE SET
                tgt.Name        = src.Name,
                tgt.ContactName = src.ContactName,
                tgt.Email       = src.Email,
                tgt.Phone       = src.Phone,
                tgt.Address     = src.Address,
                tgt.IsActive    = src.IsActive,
                tgt.UpdatedAt   = @WhenUtc,
                tgt.UpdatedBy   = @ActorUserId
        WHEN NOT MATCHED BY TARGET THEN
            INSERT (Code, Name, ContactName, Email, Phone, Address, IsActive, CreatedAt, CreatedBy)
            VALUES (src.Code, src.Name, src.ContactName, src.Email, src.Phone, src.Address, src.IsActive, @WhenUtc, @ActorUserId)
        OUTPUT $action INTO @Actions(ActionName);

        SELECT @CreatedCount = ISNULL(SUM(CASE WHEN ActionName = N'INSERT' THEN 1 ELSE 0 END), 0),
               @UpdatedCount = ISNULL(SUM(CASE WHEN ActionName = N'UPDATE' THEN 1 ELSE 0 END), 0)
        FROM @Actions;

        INSERT INTO @Errors (RowNumber, [Key], [Message])
        SELECT RowNumber, Code, ISNULL(ErrorMessage, N'Dữ liệu không hợp lệ.')
        FROM dbo.Stg_MasterSuppliers
        WHERE ImportBatchId = @ImportBatchId AND IsValid = 0
        ORDER BY RowNumber;

        SELECT @FailedCount = COUNT(1) FROM @Errors;

        INSERT INTO dbo.MasterImportBatches
            (ImportBatchId, EntityName, TotalRows, CreatedCount, UpdatedCount, FailedCount, AffectedRows, ImportedByUserId, MergedAt)
        VALUES
            (@ImportBatchId, N'suppliers', @TotalRows, @CreatedCount, @UpdatedCount, @FailedCount,
             @CreatedCount + @UpdatedCount, @ActorUserId, @WhenUtc);

        DELETE FROM dbo.Stg_MasterSuppliers WHERE ImportBatchId = @ImportBatchId;

        IF @TranCount = 0 COMMIT TRANSACTION;

        SELECT @ImportBatchId AS ImportBatchId, @TotalRows AS TotalRows,
               @CreatedCount AS CreatedCount, @UpdatedCount AS UpdatedCount,
               @FailedCount AS FailedCount, (@CreatedCount + @UpdatedCount) AS AffectedRows;
        SELECT RowNumber, [Key], [Message] FROM @Errors ORDER BY RowNumber;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mrg_sup;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MasterImport_MergeWarehouses
    @ImportBatchId UNIQUEIDENTIFIER,
    @ActorUserId   INT = NULL,
    @WhenUtc       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @TotalRows INT = 0, @CreatedCount INT = 0, @UpdatedCount INT = 0, @FailedCount INT = 0;
    DECLARE @Actions TABLE (ActionName NVARCHAR(16) NOT NULL);
    DECLARE @Errors  TABLE (RowNumber INT NOT NULL, [Key] NVARCHAR(64) NULL, [Message] NVARCHAR(500) NOT NULL);

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mrg_wh;

        SELECT @TotalRows = COUNT(1) FROM dbo.Stg_MasterWarehouses WHERE ImportBatchId = @ImportBatchId;

        ;WITH Dedup AS (
            SELECT s.*, ROW_NUMBER() OVER (PARTITION BY s.Code ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterWarehouses s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        )
        MERGE dbo.Warehouses AS tgt
        USING (SELECT Code, Name, WarehouseType, Description, IsActive FROM Dedup WHERE rn = 1) AS src
           ON tgt.Code = src.Code
        WHEN MATCHED THEN
            UPDATE SET
                tgt.Name          = src.Name,
                tgt.WarehouseType = src.WarehouseType,
                tgt.Description   = src.Description,
                tgt.IsActive      = src.IsActive,
                tgt.UpdatedAt     = @WhenUtc,
                tgt.UpdatedBy     = @ActorUserId
        WHEN NOT MATCHED BY TARGET THEN
            INSERT (Code, Name, WarehouseType, Description, IsActive, CreatedAt, CreatedBy)
            VALUES (src.Code, src.Name, src.WarehouseType, src.Description, src.IsActive, @WhenUtc, @ActorUserId)
        OUTPUT $action INTO @Actions(ActionName);

        SELECT @CreatedCount = ISNULL(SUM(CASE WHEN ActionName = N'INSERT' THEN 1 ELSE 0 END), 0),
               @UpdatedCount = ISNULL(SUM(CASE WHEN ActionName = N'UPDATE' THEN 1 ELSE 0 END), 0)
        FROM @Actions;

        INSERT INTO @Errors (RowNumber, [Key], [Message])
        SELECT RowNumber, Code, ISNULL(ErrorMessage, N'Dữ liệu không hợp lệ.')
        FROM dbo.Stg_MasterWarehouses
        WHERE ImportBatchId = @ImportBatchId AND IsValid = 0
        ORDER BY RowNumber;

        SELECT @FailedCount = COUNT(1) FROM @Errors;

        INSERT INTO dbo.MasterImportBatches
            (ImportBatchId, EntityName, TotalRows, CreatedCount, UpdatedCount, FailedCount, AffectedRows, ImportedByUserId, MergedAt)
        VALUES
            (@ImportBatchId, N'warehouses', @TotalRows, @CreatedCount, @UpdatedCount, @FailedCount,
             @CreatedCount + @UpdatedCount, @ActorUserId, @WhenUtc);

        DELETE FROM dbo.Stg_MasterWarehouses WHERE ImportBatchId = @ImportBatchId;

        IF @TranCount = 0 COMMIT TRANSACTION;

        SELECT @ImportBatchId AS ImportBatchId, @TotalRows AS TotalRows,
               @CreatedCount AS CreatedCount, @UpdatedCount AS UpdatedCount,
               @FailedCount AS FailedCount, (@CreatedCount + @UpdatedCount) AS AffectedRows;
        SELECT RowNumber, [Key], [Message] FROM @Errors ORDER BY RowNumber;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mrg_wh;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MasterImport_MergeDepartments
    @ImportBatchId UNIQUEIDENTIFIER,
    @ActorUserId   INT = NULL,
    @WhenUtc       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @TotalRows INT = 0, @CreatedCount INT = 0, @UpdatedCount INT = 0, @FailedCount INT = 0;
    DECLARE @Actions TABLE (ActionName NVARCHAR(16) NOT NULL);
    DECLARE @Errors  TABLE (RowNumber INT NOT NULL, [Key] NVARCHAR(64) NULL, [Message] NVARCHAR(500) NOT NULL);

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_mrg_dept;

        SELECT @TotalRows = COUNT(1) FROM dbo.Stg_MasterDepartments WHERE ImportBatchId = @ImportBatchId;

        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Không tìm thấy tài khoản trưởng phòng ''' + s.ManagerUserName + N'''.'
        FROM   dbo.Stg_MasterDepartments s
        LEFT JOIN dbo.UserReplicas u ON u.UserName = s.ManagerUserName
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
          AND  NULLIF(LTRIM(RTRIM(s.ManagerUserName)), N'') IS NOT NULL AND u.Id IS NULL;

        ;WITH Dedup AS (
            SELECT s.*, ROW_NUMBER() OVER (PARTITION BY s.Code ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterDepartments s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        ),
        Src AS (
            SELECT d.Code, d.Name, u.Id AS ManagerUserId, d.IsActive
            FROM Dedup d
            LEFT JOIN dbo.UserReplicas u ON u.UserName = NULLIF(LTRIM(RTRIM(d.ManagerUserName)), N'')
            WHERE d.rn = 1
        )
        MERGE dbo.Departments AS tgt
        USING Src AS src
           ON tgt.Code = src.Code
        WHEN MATCHED THEN
            UPDATE SET
                tgt.Name          = src.Name,
                tgt.ManagerUserId = src.ManagerUserId,
                tgt.IsActive      = src.IsActive,
                tgt.UpdatedAt     = @WhenUtc,
                tgt.UpdatedBy     = @ActorUserId
        WHEN NOT MATCHED BY TARGET THEN
            INSERT (Code, Name, ManagerUserId, IsActive, CreatedAt, CreatedBy)
            VALUES (src.Code, src.Name, src.ManagerUserId, src.IsActive, @WhenUtc, @ActorUserId)
        OUTPUT $action INTO @Actions(ActionName);

        SELECT @CreatedCount = ISNULL(SUM(CASE WHEN ActionName = N'INSERT' THEN 1 ELSE 0 END), 0),
               @UpdatedCount = ISNULL(SUM(CASE WHEN ActionName = N'UPDATE' THEN 1 ELSE 0 END), 0)
        FROM @Actions;

        INSERT INTO @Errors (RowNumber, [Key], [Message])
        SELECT RowNumber, Code, ISNULL(ErrorMessage, N'Dữ liệu không hợp lệ.')
        FROM dbo.Stg_MasterDepartments
        WHERE ImportBatchId = @ImportBatchId AND IsValid = 0
        ORDER BY RowNumber;

        SELECT @FailedCount = COUNT(1) FROM @Errors;

        INSERT INTO dbo.MasterImportBatches
            (ImportBatchId, EntityName, TotalRows, CreatedCount, UpdatedCount, FailedCount, AffectedRows, ImportedByUserId, MergedAt)
        VALUES
            (@ImportBatchId, N'departments', @TotalRows, @CreatedCount, @UpdatedCount, @FailedCount,
             @CreatedCount + @UpdatedCount, @ActorUserId, @WhenUtc);

        DELETE FROM dbo.Stg_MasterDepartments WHERE ImportBatchId = @ImportBatchId;

        IF @TranCount = 0 COMMIT TRANSACTION;

        SELECT @ImportBatchId AS ImportBatchId, @TotalRows AS TotalRows,
               @CreatedCount AS CreatedCount, @UpdatedCount AS UpdatedCount,
               @FailedCount AS FailedCount, (@CreatedCount + @UpdatedCount) AS AffectedRows;
        SELECT RowNumber, [Key], [Message] FROM @Errors ORDER BY RowNumber;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mrg_dept;
        THROW;
    END CATCH
END
GO
