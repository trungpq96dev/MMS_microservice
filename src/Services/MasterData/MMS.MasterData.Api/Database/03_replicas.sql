/* Ban sao du lieu cua service khac, cap nhat bang event. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* Nguon su that: Identity. Chi ghi boi cac handler trong Messaging/. */
IF OBJECT_ID('dbo.UserReplicas','U') IS NULL
CREATE TABLE dbo.UserReplicas
(
    Id       INT           NOT NULL CONSTRAINT PK_UserReplicas PRIMARY KEY,
    UserName NVARCHAR(64)  NOT NULL,
    FullName NVARCHAR(200) NOT NULL,
    IsActive BIT           NOT NULL,
    Version  BIGINT        NOT NULL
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
