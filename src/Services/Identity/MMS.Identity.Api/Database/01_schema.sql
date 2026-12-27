/* Bang thuoc so huu cua service nay. Khong co FK sang service khac. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF TYPE_ID('dbo.IntIdList') IS NULL
    CREATE TYPE dbo.IntIdList AS TABLE (Id INT NOT NULL PRIMARY KEY);
GO

IF OBJECT_ID('dbo.Roles','U') IS NULL
BEGIN
CREATE TABLE dbo.[Roles]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(32) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [Description] NVARCHAR(256) NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_Roles_IsActive] DEFAULT ((1)),
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_Roles_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_Roles] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Roles_Code] UNIQUE NONCLUSTERED ([Code])
);

END
GO

IF OBJECT_ID('dbo.Users','U') IS NULL
BEGIN
CREATE TABLE dbo.[Users]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [UserName] NVARCHAR(64) NOT NULL,
    [PasswordHash] NVARCHAR(256) NOT NULL,
    [FullName] NVARCHAR(128) NOT NULL,
    [Email] NVARCHAR(256) NOT NULL,
    [DepartmentId] INT NULL,
    [PhoneNumber] NVARCHAR(32) NULL,
    [IsActive] BIT NOT NULL CONSTRAINT [DF_Users_IsActive] DEFAULT ((1)),
    [MustChangePassword] BIT NOT NULL CONSTRAINT [DF_Users_MustChangePwd] DEFAULT ((0)),
    [LastLoginAt] DATETIME2(3) NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_Users_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedBy] INT NULL,
    [UpdatedAt] DATETIME2(3) NULL,
    [UpdatedBy] INT NULL,
    [RowVersion] ROWVERSION NOT NULL,
    [JobTitle] NVARCHAR(100) NULL,
    CONSTRAINT [PK_Users] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Users_UserName] UNIQUE NONCLUSTERED ([UserName])
);
CREATE INDEX [IX_Users_DepartmentId] ON dbo.[Users] ([DepartmentId]) INCLUDE ([FullName], [Email], [IsActive]);
CREATE INDEX [IX_Users_Email] ON dbo.[Users] ([Email]);
END
GO

IF OBJECT_ID('dbo.UserRoles','U') IS NULL
BEGIN
CREATE TABLE dbo.[UserRoles]
(
    [UserId] INT NOT NULL,
    [RoleId] INT NOT NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_UserRoles_CreatedAt] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK_UserRoles] PRIMARY KEY CLUSTERED ([UserId], [RoleId]),
    CONSTRAINT [FK_UserRoles_Users] FOREIGN KEY ([UserId]) REFERENCES dbo.[Users] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_UserRoles_Roles] FOREIGN KEY ([RoleId]) REFERENCES dbo.[Roles] ([Id])
);

END
GO

IF OBJECT_ID('dbo.Permissions','U') IS NULL
BEGIN
CREATE TABLE dbo.[Permissions]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [Code] NVARCHAR(64) NOT NULL,
    [ModuleGroup] NVARCHAR(32) NOT NULL,
    [MenuKey] NVARCHAR(48) NOT NULL,
    [MenuLabel] NVARCHAR(100) NOT NULL,
    [ActionType] NVARCHAR(24) NOT NULL,
    [Name] NVARCHAR(128) NOT NULL,
    [Description] NVARCHAR(256) NULL,
    [SortOrder] INT NOT NULL CONSTRAINT [DF_Permissions_Sort] DEFAULT ((0)),
    CONSTRAINT [PK_Permissions] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_Permissions_Code] UNIQUE NONCLUSTERED ([Code])
);

END
GO

IF OBJECT_ID('dbo.RolePermissions','U') IS NULL
BEGIN
CREATE TABLE dbo.[RolePermissions]
(
    [RoleId] INT NOT NULL,
    [PermissionId] INT NOT NULL,
    [GrantedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_RolePerms_At] DEFAULT (sysutcdatetime()),
    [GrantedByUserId] INT NULL,
    CONSTRAINT [PK_RolePermissions] PRIMARY KEY CLUSTERED ([RoleId], [PermissionId]),
    CONSTRAINT [FK_RolePermissions_Role] FOREIGN KEY ([RoleId]) REFERENCES dbo.[Roles] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_RolePermissions_Perm] FOREIGN KEY ([PermissionId]) REFERENCES dbo.[Permissions] ([Id]) ON DELETE CASCADE
);

END
GO

IF OBJECT_ID('dbo.RefreshTokens','U') IS NULL
BEGIN
CREATE TABLE dbo.[RefreshTokens]
(
    [Id] BIGINT IDENTITY(1,1) NOT NULL,
    [UserId] INT NOT NULL,
    [TokenHash] NVARCHAR(128) NOT NULL,
    [ExpiresAt] DATETIME2(3) NOT NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_RefreshTokens_CreatedAt] DEFAULT (sysutcdatetime()),
    [CreatedByIp] NVARCHAR(64) NULL,
    [DeviceId] NVARCHAR(128) NULL,
    [RevokedAt] DATETIME2(3) NULL,
    [RevokedReason] NVARCHAR(128) NULL,
    [ReplacedByTokenHash] NVARCHAR(128) NULL,
    CONSTRAINT [PK_RefreshTokens] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [UQ_RefreshTokens_TokenHash] UNIQUE NONCLUSTERED ([TokenHash]),
    CONSTRAINT [FK_RefreshTokens_Users] FOREIGN KEY ([UserId]) REFERENCES dbo.[Users] ([Id]) ON DELETE CASCADE
);
CREATE INDEX [IX_RefreshTokens_UserId_Active] ON dbo.[RefreshTokens] ([UserId], [ExpiresAt]) WHERE ([RevokedAt] IS NULL);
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

