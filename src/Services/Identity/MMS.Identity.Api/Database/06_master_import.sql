/* Nhap Excel nguoi dung va vai tro: bang tam + MERGE. */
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

IF OBJECT_ID('dbo.Stg_MasterUsers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stg_MasterUsers
    (
        Id                 BIGINT           IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ImportBatchId      UNIQUEIDENTIFIER NOT NULL,
        RowNumber          INT              NOT NULL,
        UserName           NVARCHAR(64)     NULL,
        PasswordHash       NVARCHAR(256)    NULL,
        FullName           NVARCHAR(128)    NULL,
        Email              NVARCHAR(256)    NULL,
        DepartmentCode     NVARCHAR(32)     NULL,
        PhoneNumber        NVARCHAR(32)     NULL,
        RoleCodes          NVARCHAR(256)    NULL,
        IsActive           BIT              NOT NULL DEFAULT (1),
        MustChangePassword BIT              NOT NULL DEFAULT (0),
        HasNewPassword     BIT              NOT NULL DEFAULT (0),
        IsValid            BIT              NOT NULL DEFAULT (1),
        ErrorMessage       NVARCHAR(500)    NULL
    );
    CREATE INDEX IX_Stg_MasterUsers_Batch ON dbo.Stg_MasterUsers (ImportBatchId, RowNumber);
END
GO

IF OBJECT_ID('dbo.Stg_MasterRoles', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stg_MasterRoles
    (
        Id            BIGINT           IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ImportBatchId UNIQUEIDENTIFIER NOT NULL,
        RowNumber     INT              NOT NULL,
        Code          NVARCHAR(32)     NULL,
        Name          NVARCHAR(128)    NULL,
        Description   NVARCHAR(256)    NULL,
        IsActive      BIT              NOT NULL DEFAULT (1),
        IsValid       BIT              NOT NULL DEFAULT (1),
        ErrorMessage  NVARCHAR(500)    NULL
    );
    CREATE INDEX IX_Stg_MasterRoles_Batch ON dbo.Stg_MasterRoles (ImportBatchId, RowNumber);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MasterImport_MergeUsers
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
        ELSE SAVE TRANSACTION sp_mrg_usr;

        SELECT @TotalRows = COUNT(1) FROM dbo.Stg_MasterUsers WHERE ImportBatchId = @ImportBatchId;

        -- Validate DepartmentCode
        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Không tìm thấy DepartmentCode ''' + s.DepartmentCode + N'''.'
        FROM   dbo.Stg_MasterUsers s
        LEFT JOIN dbo.DepartmentReplicas d ON d.Code = s.DepartmentCode
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
          AND  NULLIF(LTRIM(RTRIM(s.DepartmentCode)), N'') IS NOT NULL AND d.Id IS NULL;

        -- Validate RoleCodes (từng mã phân tách bởi dấu phẩy phải tồn tại trong dbo.Roles)
        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Có RoleCode không tồn tại trong hệ thống: ' + ISNULL(s.RoleCodes, N'')
        FROM   dbo.Stg_MasterUsers s
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
          AND  EXISTS (
              SELECT 1
              FROM STRING_SPLIT(REPLACE(ISNULL(s.RoleCodes, N''), N';', N','), N',') tok
              LEFT JOIN dbo.Roles r ON r.Code = LTRIM(RTRIM(tok.[value]))
              WHERE NULLIF(LTRIM(RTRIM(tok.[value])), N'') IS NOT NULL
                AND r.Id IS NULL
          );

        ;WITH Dedup AS (
            SELECT s.*, ROW_NUMBER() OVER (PARTITION BY s.UserName ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterUsers s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        ),
        Src AS (
            SELECT d.UserName, d.PasswordHash, d.FullName, d.Email,
                   dept.Id AS DepartmentId, d.PhoneNumber, d.IsActive,
                   d.MustChangePassword, d.HasNewPassword, d.RoleCodes
            FROM Dedup d
            LEFT JOIN dbo.DepartmentReplicas dept ON dept.Code = NULLIF(LTRIM(RTRIM(d.DepartmentCode)), N'')
            WHERE d.rn = 1
        )
        MERGE dbo.Users AS tgt
        USING Src AS src
           ON tgt.UserName = src.UserName
        WHEN MATCHED THEN
            UPDATE SET
                tgt.FullName           = src.FullName,
                tgt.Email              = src.Email,
                tgt.DepartmentId       = src.DepartmentId,
                tgt.PhoneNumber        = src.PhoneNumber,
                tgt.IsActive           = src.IsActive,
                tgt.PasswordHash       = CASE WHEN src.HasNewPassword = 1 THEN src.PasswordHash ELSE tgt.PasswordHash END,
                tgt.MustChangePassword = CASE WHEN src.HasNewPassword = 1 THEN 0 ELSE tgt.MustChangePassword END,
                tgt.UpdatedAt          = @WhenUtc,
                tgt.UpdatedBy          = @ActorUserId
        WHEN NOT MATCHED BY TARGET THEN
            INSERT (UserName, PasswordHash, FullName, Email, DepartmentId, PhoneNumber,
                    IsActive, MustChangePassword, CreatedAt, CreatedBy)
            VALUES (src.UserName, src.PasswordHash, src.FullName, src.Email, src.DepartmentId, src.PhoneNumber,
                    src.IsActive, src.MustChangePassword, @WhenUtc, @ActorUserId)
        OUTPUT $action INTO @Actions(ActionName);

        -- Đồng bộ UserRoles cho các user vừa MERGE
        DECLARE @DesiredRoles TABLE (UserId INT NOT NULL, RoleId INT NOT NULL);
        ;WITH Dedup AS (
            SELECT s.*, ROW_NUMBER() OVER (PARTITION BY s.UserName ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterUsers s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        )
        INSERT INTO @DesiredRoles (UserId, RoleId)
        SELECT DISTINCT u.Id, r.Id
        FROM Dedup d
        JOIN dbo.Users u ON u.UserName = d.UserName
        CROSS APPLY STRING_SPLIT(REPLACE(ISNULL(d.RoleCodes, N''), N';', N','), N',') tok
        JOIN dbo.Roles r ON r.Code = LTRIM(RTRIM(tok.[value]))
        WHERE d.rn = 1 AND NULLIF(LTRIM(RTRIM(tok.[value])), N'') IS NOT NULL;

        DELETE ur
        FROM dbo.UserRoles ur
        WHERE ur.UserId IN (SELECT DISTINCT UserId FROM @DesiredRoles)
          AND NOT EXISTS (SELECT 1 FROM @DesiredRoles dr WHERE dr.UserId = ur.UserId AND dr.RoleId = ur.RoleId);

        INSERT INTO dbo.UserRoles (UserId, RoleId, CreatedAt)
        SELECT dr.UserId, dr.RoleId, @WhenUtc
        FROM @DesiredRoles dr
        WHERE NOT EXISTS (SELECT 1 FROM dbo.UserRoles ur WHERE ur.UserId = dr.UserId AND ur.RoleId = dr.RoleId);

        SELECT @CreatedCount = ISNULL(SUM(CASE WHEN ActionName = N'INSERT' THEN 1 ELSE 0 END), 0),
               @UpdatedCount = ISNULL(SUM(CASE WHEN ActionName = N'UPDATE' THEN 1 ELSE 0 END), 0)
        FROM @Actions;

        INSERT INTO @Errors (RowNumber, [Key], [Message])
        SELECT RowNumber, UserName, ISNULL(ErrorMessage, N'Dữ liệu không hợp lệ.')
        FROM dbo.Stg_MasterUsers
        WHERE ImportBatchId = @ImportBatchId AND IsValid = 0
        ORDER BY RowNumber;

        SELECT @FailedCount = COUNT(1) FROM @Errors;

        INSERT INTO dbo.MasterImportBatches
            (ImportBatchId, EntityName, TotalRows, CreatedCount, UpdatedCount, FailedCount, AffectedRows, ImportedByUserId, MergedAt)
        VALUES
            (@ImportBatchId, N'users', @TotalRows, @CreatedCount, @UpdatedCount, @FailedCount,
             @CreatedCount + @UpdatedCount, @ActorUserId, @WhenUtc);

        DELETE FROM dbo.Stg_MasterUsers WHERE ImportBatchId = @ImportBatchId;

        IF @TranCount = 0 COMMIT TRANSACTION;

        SELECT @ImportBatchId AS ImportBatchId, @TotalRows AS TotalRows,
               @CreatedCount AS CreatedCount, @UpdatedCount AS UpdatedCount,
               @FailedCount AS FailedCount, (@CreatedCount + @UpdatedCount) AS AffectedRows;
        SELECT RowNumber, [Key], [Message] FROM @Errors ORDER BY RowNumber;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mrg_usr;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_MasterImport_MergeRoles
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
        ELSE SAVE TRANSACTION sp_mrg_role;

        SELECT @TotalRows = COUNT(1) FROM dbo.Stg_MasterRoles WHERE ImportBatchId = @ImportBatchId;

        -- Chỉ cho phép cập nhật các vai trò hệ thống đã tồn tại
        UPDATE s
        SET    s.IsValid      = 0,
               s.ErrorMessage = N'Mã vai trò ''' + ISNULL(s.Code, N'') + N''' không thuộc tập vai trò hệ thống.'
        FROM   dbo.Stg_MasterRoles s
        LEFT JOIN dbo.Roles r ON r.Code = s.Code
        WHERE  s.ImportBatchId = @ImportBatchId AND s.IsValid = 1 AND r.Id IS NULL;

        ;WITH Dedup AS (
            SELECT s.*, ROW_NUMBER() OVER (PARTITION BY s.Code ORDER BY s.RowNumber DESC) AS rn
            FROM dbo.Stg_MasterRoles s
            WHERE s.ImportBatchId = @ImportBatchId AND s.IsValid = 1
        )
        MERGE dbo.Roles AS tgt
        USING (SELECT Code, Name, Description, IsActive FROM Dedup WHERE rn = 1) AS src
           ON tgt.Code = src.Code
        WHEN MATCHED THEN
            UPDATE SET
                tgt.Name        = src.Name,
                tgt.Description = src.Description,
                tgt.IsActive    = src.IsActive
        OUTPUT $action INTO @Actions(ActionName);

        SELECT @CreatedCount = ISNULL(SUM(CASE WHEN ActionName = N'INSERT' THEN 1 ELSE 0 END), 0),
               @UpdatedCount = ISNULL(SUM(CASE WHEN ActionName = N'UPDATE' THEN 1 ELSE 0 END), 0)
        FROM @Actions;

        INSERT INTO @Errors (RowNumber, [Key], [Message])
        SELECT RowNumber, Code, ISNULL(ErrorMessage, N'Dữ liệu không hợp lệ.')
        FROM dbo.Stg_MasterRoles
        WHERE ImportBatchId = @ImportBatchId AND IsValid = 0
        ORDER BY RowNumber;

        SELECT @FailedCount = COUNT(1) FROM @Errors;

        INSERT INTO dbo.MasterImportBatches
            (ImportBatchId, EntityName, TotalRows, CreatedCount, UpdatedCount, FailedCount, AffectedRows, ImportedByUserId, MergedAt)
        VALUES
            (@ImportBatchId, N'roles', @TotalRows, @CreatedCount, @UpdatedCount, @FailedCount,
             @CreatedCount + @UpdatedCount, @ActorUserId, @WhenUtc);

        DELETE FROM dbo.Stg_MasterRoles WHERE ImportBatchId = @ImportBatchId;

        IF @TranCount = 0 COMMIT TRANSACTION;

        SELECT @ImportBatchId AS ImportBatchId, @TotalRows AS TotalRows,
               @CreatedCount AS CreatedCount, @UpdatedCount AS UpdatedCount,
               @FailedCount AS FailedCount, (@CreatedCount + @UpdatedCount) AS AffectedRows;
        SELECT RowNumber, [Key], [Message] FROM @Errors ORDER BY RowNumber;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_mrg_role;
        THROW;
    END CATCH
END
GO
