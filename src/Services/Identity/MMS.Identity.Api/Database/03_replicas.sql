/* Ban sao du lieu cua service khac, cap nhat bang event. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* Nguon su that: MasterData. Chi ghi boi DepartmentChangedHandler. */
IF OBJECT_ID('dbo.DepartmentReplicas','U') IS NULL
CREATE TABLE dbo.DepartmentReplicas
(
    Id       INT           NOT NULL CONSTRAINT PK_DepartmentReplicas PRIMARY KEY,
    Code     NVARCHAR(64)  NOT NULL,
    Name     NVARCHAR(200) NOT NULL,
    IsActive BIT           NOT NULL,
    Version  BIGINT        NOT NULL
);
GO
