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

/* ======================================== 5. RBAC PERMISSION STORED PROCS == */

CREATE OR ALTER PROCEDURE dbo.usp_Permissions_ListAll
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Code, ModuleGroup, MenuKey, MenuLabel, ActionType, Name, Description, SortOrder
    FROM dbo.Permissions
    ORDER BY SortOrder ASC, Id ASC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_RefreshTokens_GetByHash
    @TokenHash NVARCHAR(128)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, DeviceId,
           RevokedAt, RevokedReason, ReplacedByTokenHash
    FROM dbo.RefreshTokens
    WHERE TokenHash = @TokenHash;
END
GO

/* ========================================================= REFRESH TOKENS == */

CREATE OR ALTER PROCEDURE dbo.usp_RefreshTokens_Insert
    @UserId      INT,
    @TokenHash   NVARCHAR(128),
    @ExpiresAt   DATETIME2(3),
    @CreatedAt   DATETIME2(3),
    @CreatedByIp NVARCHAR(64)  = NULL,
    @DeviceId    NVARCHAR(128) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.RefreshTokens (UserId, TokenHash, ExpiresAt, CreatedAt, CreatedByIp, DeviceId)
    OUTPUT INSERTED.Id
    VALUES (@UserId, @TokenHash, @ExpiresAt, @CreatedAt, @CreatedByIp, @DeviceId);
END
GO

/* =============================================================================
   62_refresh_token_revoke_rowcount.sql
   C21: hai lần refresh song song cùng một token phải chỉ có một cái thắng.

   Thu hồi token cũ là một UPDATE có điều kiện `RevokedAt IS NULL`, nên ở mức
   database nó đã đúng — chỉ là không ai hỏi nó đổi được mấy dòng. Hai tab cùng
   gửi một refresh token thì cả hai nhận cặp token mới, và chuỗi xoay vòng tách
   làm đôi: phát hiện "token đã thu hồi mà vẫn dùng" sau đó sẽ đá văng cả hai.

   Trả @@ROWCOUNT để AuthService biết mình có phải người thắng không; thua thì
   hủy giao dịch và trả 401, token vừa phát không bao giờ ra tới client.
   ============================================================================= */

CREATE OR ALTER PROCEDURE dbo.usp_RefreshTokens_Revoke
    @Id                  BIGINT,
    @Reason              NVARCHAR(128),
    @ReplacedByTokenHash NVARCHAR(128) = NULL,
    @WhenUtc             DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.RefreshTokens
    SET    RevokedAt           = @WhenUtc,
           RevokedReason       = @Reason,
           ReplacedByTokenHash = @ReplacedByTokenHash
    WHERE  Id = @Id AND RevokedAt IS NULL;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_RefreshTokens_RevokeAllForUser
    @UserId  INT,
    @Reason  NVARCHAR(128),
    @WhenUtc DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.RefreshTokens
    SET    RevokedAt     = @WhenUtc,
           RevokedReason = @Reason
    WHERE  UserId = @UserId AND RevokedAt IS NULL;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Roles_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT r.Id, r.Code, r.Name, r.Description, r.IsActive, r.CreatedAt,
           COUNT(ur.UserId) AS UserCount
    FROM dbo.Roles r
    LEFT JOIN dbo.UserRoles ur ON ur.RoleId = r.Id
    WHERE r.Id = @Id
    GROUP BY r.Id, r.Code, r.Name, r.Description, r.IsActive, r.CreatedAt;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Roles_Insert
    @Code        NVARCHAR(32),
    @Name        NVARCHAR(128),
    @Description NVARCHAR(256) = NULL,
    @IsActive    BIT           = 1
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_role_ins;

        INSERT INTO dbo.Roles (Code, Name, Description, IsActive)
        VALUES (@Code, @Name, @Description, @IsActive);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_role_ins;
        THROW;
    END CATCH
END
GO

/* ============================================================ ROLES CRUD == */

CREATE OR ALTER PROCEDURE dbo.usp_Roles_ListAll
AS
BEGIN
    SET NOCOUNT ON;

    SELECT r.Id, r.Code, r.Name, r.Description, r.IsActive, r.CreatedAt,
           COUNT(ur.UserId) AS UserCount
    FROM dbo.Roles r
    LEFT JOIN dbo.UserRoles ur ON ur.RoleId = r.Id
    GROUP BY r.Id, r.Code, r.Name, r.Description, r.IsActive, r.CreatedAt
    ORDER BY r.Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Roles_ListPermissionCodes
AS
BEGIN
    SET NOCOUNT ON;

    SELECT r.Id AS RoleId, r.Code AS RoleCode, p.Code AS PermissionCode
    FROM dbo.RolePermissions rp
    JOIN dbo.Roles       r ON r.Id = rp.RoleId
    JOIN dbo.Permissions p ON p.Id = rp.PermissionId
    WHERE r.IsActive = 1
    ORDER BY r.Id, p.SortOrder;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Roles_SetPermissions
    @RoleId          INT,
    @PermissionCodes NVARCHAR(MAX), -- CSV list of Permission.Code
    @GrantedByUserId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_role_perms;

        DELETE FROM dbo.RolePermissions WHERE RoleId = @RoleId;

        IF NULLIF(LTRIM(RTRIM(@PermissionCodes)), N'') IS NOT NULL
        BEGIN
            INSERT INTO dbo.RolePermissions (RoleId, PermissionId, GrantedAt, GrantedByUserId)
            SELECT DISTINCT @RoleId, p.Id, SYSUTCDATETIME(), @GrantedByUserId
            FROM STRING_SPLIT(@PermissionCodes, N',') s
            JOIN dbo.Permissions p ON p.Code = LTRIM(RTRIM(s.value));

            SET @AffectedRows = @@ROWCOUNT;
        END

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_role_perms;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Roles_Update
    @Id          INT,
    @Name        NVARCHAR(128),
    @Description NVARCHAR(256) = NULL,
    @IsActive    BIT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_role_upd;

        UPDATE dbo.Roles
        SET    Name        = @Name,
               Description = @Description,
               IsActive    = @IsActive
        WHERE  Id = @Id;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_role_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT u.Id, u.UserName, u.PasswordHash, u.FullName, u.Email, u.DepartmentId,
           u.PhoneNumber, u.JobTitle, u.IsActive, u.MustChangePassword, u.LastLoginAt,
           u.CreatedAt, u.CreatedBy, u.UpdatedAt, u.UpdatedBy, u.RowVersion,
           d.Name AS DepartmentName
    FROM dbo.Users u
    LEFT JOIN dbo.DepartmentReplicas d ON d.Id = u.DepartmentId
    WHERE u.Id = @Id;

    SELECT r.Code
    FROM dbo.UserRoles ur
    JOIN dbo.Roles r ON r.Id = ur.RoleId
    WHERE ur.UserId = @Id AND r.IsActive = 1;
END
GO

/* ======================================== 4. UPDATED USERS STORED PROCS == */

CREATE OR ALTER PROCEDURE dbo.usp_Users_GetByUserName
    @UserName NVARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT u.Id, u.UserName, u.PasswordHash, u.FullName, u.Email, u.DepartmentId,
           u.PhoneNumber, u.JobTitle, u.IsActive, u.MustChangePassword, u.LastLoginAt,
           u.CreatedAt, u.CreatedBy, u.UpdatedAt, u.UpdatedBy, u.RowVersion,
           d.Name AS DepartmentName
    FROM dbo.Users u
    LEFT JOIN dbo.DepartmentReplicas d ON d.Id = u.DepartmentId
    WHERE u.UserName = @UserName;

    SELECT r.Code
    FROM dbo.UserRoles ur
    JOIN dbo.Roles r ON r.Id = ur.RoleId
    JOIN dbo.Users u ON u.Id = ur.UserId
    WHERE u.UserName = @UserName AND r.IsActive = 1;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_GetEffectivePermissions
    @UserId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT DISTINCT p.Code
    FROM dbo.UserRoles ur
    JOIN dbo.Roles           r  ON r.Id  = ur.RoleId AND r.IsActive = 1
    JOIN dbo.RolePermissions rp ON rp.RoleId = r.Id
    JOIN dbo.Permissions     p  ON p.Id  = rp.PermissionId
    WHERE ur.UserId = @UserId
    ORDER BY p.Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_GetPendingSeedUserNames
    @Placeholder NVARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT UserName
    FROM dbo.Users
    WHERE PasswordHash = @Placeholder
    ORDER BY UserName;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_Insert
    @UserName           NVARCHAR(64),
    @PasswordHash       NVARCHAR(256),
    @FullName           NVARCHAR(128),
    @Email              NVARCHAR(256),
    @DepartmentId       INT           = NULL,
    @PhoneNumber        NVARCHAR(32)  = NULL,
    @JobTitle           NVARCHAR(100) = NULL,
    @IsActive           BIT,
    @MustChangePassword BIT,
    @CreatedAt          DATETIME2(3),
    @CreatedBy          INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @NewId INT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_usr_ins;

        INSERT INTO dbo.Users
            (UserName, PasswordHash, FullName, Email, DepartmentId, PhoneNumber, JobTitle,
             IsActive, MustChangePassword, CreatedAt, CreatedBy)
        VALUES
            (@UserName, @PasswordHash, @FullName, @Email, @DepartmentId, @PhoneNumber, @JobTitle,
             @IsActive, @MustChangePassword, @CreatedAt, @CreatedBy);

        SET @AffectedRows = @@ROWCOUNT;
        SET @NewId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @NewId AS Id, @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_usr_ins;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_ResetPassword
    @Id                 INT,
    @PasswordHash       NVARCHAR(256),
    @MustChangePassword BIT,
    @UpdatedAt          DATETIME2(3),
    @UpdatedBy          INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_usr_pwd;

        UPDATE dbo.Users
        SET    PasswordHash       = @PasswordHash,
               MustChangePassword = @MustChangePassword,
               UpdatedAt          = @UpdatedAt,
               UpdatedBy          = @UpdatedBy
        WHERE  Id = @Id;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_usr_pwd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_Search
    @UserName   NVARCHAR(200) = NULL,   -- cột Username
    @FullName   NVARCHAR(200) = NULL,   -- cột Full Name
    @Contact    NVARCHAR(200) = NULL,   -- cột Email & Phone
    @Department NVARCHAR(200) = NULL,   -- cột Department
    @JobTitle   NVARCHAR(200) = NULL,   -- cột Job Title
    @IsActive BIT           = NULL,
    @SortBy   NVARCHAR(64)  = NULL,
    @SortDesc BIT           = 0,
    @Offset   INT           = 0,
    @PageSize INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    /* Mỗi cột một tham số thay cho một ô tìm kiếm gộp: ô gộp OR qua mọi cột
       nên quét toàn bảng, còn các tham số này AND với nhau. Cột Email & Phone
       hiển thị chung nên dùng chung một tham số. */
    DECLARE @UserNameLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@UserName)),   N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@UserName))   + N'%' END;
    DECLARE @FullNameLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@FullName)),   N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@FullName))   + N'%' END;
    DECLARE @ContactLike  NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Contact)),    N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Contact))    + N'%' END;
    DECLARE @DeptLike     NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@Department)), N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@Department)) + N'%' END;
    DECLARE @JobTitleLike NVARCHAR(204) = CASE WHEN NULLIF(LTRIM(RTRIM(@JobTitle)),   N'') IS NULL THEN NULL ELSE N'%' + LTRIM(RTRIM(@JobTitle))   + N'%' END;

    SELECT COUNT(1)
    FROM dbo.Users u
    LEFT JOIN dbo.DepartmentReplicas d ON d.Id = u.DepartmentId
    WHERE (@UserNameLike IS NULL OR u.UserName LIKE @UserNameLike)
      AND (@FullNameLike IS NULL OR u.FullName LIKE @FullNameLike)
      AND (@ContactLike  IS NULL OR u.Email LIKE @ContactLike OR u.PhoneNumber LIKE @ContactLike)
      AND (@DeptLike     IS NULL OR d.Name LIKE @DeptLike)
      AND (@JobTitleLike IS NULL OR u.JobTitle LIKE @JobTitleLike)
      AND (@IsActive     IS NULL OR u.IsActive = @IsActive);

    DECLARE @PageUsers TABLE (RowNum INT IDENTITY(1,1) NOT NULL PRIMARY KEY, Id INT NOT NULL);
    INSERT INTO @PageUsers (Id)
    SELECT u.Id
    FROM dbo.Users u
    LEFT JOIN dbo.DepartmentReplicas d ON d.Id = u.DepartmentId
    WHERE (@UserNameLike IS NULL OR u.UserName LIKE @UserNameLike)
      AND (@FullNameLike IS NULL OR u.FullName LIKE @FullNameLike)
      AND (@ContactLike  IS NULL OR u.Email LIKE @ContactLike OR u.PhoneNumber LIKE @ContactLike)
      AND (@DeptLike     IS NULL OR d.Name LIKE @DeptLike)
      AND (@JobTitleLike IS NULL OR u.JobTitle LIKE @JobTitleLike)
      AND (@IsActive     IS NULL OR u.IsActive = @IsActive)
    ORDER BY u.UserName ASC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT u.Id, u.UserName, u.FullName, u.Email, u.DepartmentId,
           u.PhoneNumber, u.JobTitle, u.IsActive, u.MustChangePassword, u.LastLoginAt,
           u.CreatedAt, u.CreatedBy, u.UpdatedAt, u.UpdatedBy, u.RowVersion,
           d.Name AS DepartmentName
    FROM @PageUsers p
    JOIN dbo.Users u ON u.Id = p.Id
    LEFT JOIN dbo.DepartmentReplicas d ON d.Id = u.DepartmentId
    ORDER BY p.RowNum;

    SELECT ur.UserId, r.Code
    FROM dbo.UserRoles ur
    JOIN dbo.Roles r ON r.Id = ur.RoleId
    WHERE ur.UserId IN (SELECT Id FROM @PageUsers) AND r.IsActive = 1
    ORDER BY r.Code;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_SetActive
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
        ELSE SAVE TRANSACTION sp_usr_act;

        UPDATE dbo.Users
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
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_usr_act;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_SetPasswordHash
    @UserName     NVARCHAR(64),
    @PasswordHash NVARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Users
    SET    PasswordHash = @PasswordHash,
           UpdatedAt    = SYSUTCDATETIME()
    WHERE  UserName = @UserName;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_SetRoles
    @UserId    INT,
    @RoleIds   dbo.IntIdList READONLY,
    @CreatedAt DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @DeletedRows INT = 0;
    DECLARE @InsertedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_usr_roles;

        DELETE ur
        FROM dbo.UserRoles ur
        WHERE ur.UserId = @UserId
          AND NOT EXISTS (SELECT 1 FROM @RoleIds r WHERE r.Id = ur.RoleId);
        SET @DeletedRows = @@ROWCOUNT;

        INSERT INTO dbo.UserRoles (UserId, RoleId, CreatedAt)
        SELECT @UserId, r.Id, @CreatedAt
        FROM @RoleIds r
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.UserRoles ur
            WHERE ur.UserId = @UserId AND ur.RoleId = r.Id
        );
        SET @InsertedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT (@DeletedRows + @InsertedRows) AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_usr_roles;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_Update
    @Id                 INT,
    @FullName           NVARCHAR(128),
    @Email              NVARCHAR(256),
    @DepartmentId       INT           = NULL,
    @PhoneNumber        NVARCHAR(32)  = NULL,
    @JobTitle           NVARCHAR(100) = NULL,
    @IsActive           BIT,
    @MustChangePassword BIT,
    @UpdatedAt          DATETIME2(3),
    @UpdatedBy          INT           = NULL,
    @RowVersion         VARBINARY(8)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TranCount INT = @@TRANCOUNT;
    DECLARE @AffectedRows INT = 0;

    BEGIN TRY
        IF @TranCount = 0 BEGIN TRANSACTION;
        ELSE SAVE TRANSACTION sp_usr_upd;

        UPDATE dbo.Users
        SET    FullName           = @FullName,
               Email              = @Email,
               DepartmentId       = @DepartmentId,
               PhoneNumber        = @PhoneNumber,
               JobTitle           = @JobTitle,
               IsActive           = @IsActive,
               MustChangePassword = @MustChangePassword,
               UpdatedAt          = @UpdatedAt,
               UpdatedBy          = @UpdatedBy
        WHERE  Id = @Id AND RowVersion = @RowVersion;

        SET @AffectedRows = @@ROWCOUNT;

        IF @TranCount = 0 COMMIT TRANSACTION;
        SELECT @AffectedRows AS AffectedRows;
    END TRY
    BEGIN CATCH
        IF @TranCount = 0 BEGIN IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; END
        ELSE IF XACT_STATE() = 1 ROLLBACK TRANSACTION sp_usr_upd;
        THROW;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_UpdateLastLogin
    @UserId  INT,
    @WhenUtc DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Users
    SET    LastLoginAt = @WhenUtc
    WHERE  Id = @UserId;
END
GO

