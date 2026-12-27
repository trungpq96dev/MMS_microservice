/* Ban sao du lieu cua Identity, chi ghi boi ReplicaHandler. */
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

