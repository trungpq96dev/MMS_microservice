/* Audit gom tu moi service. Ban goc van nam o tung service. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.AuditLogs','U') IS NULL
BEGIN
CREATE TABLE dbo.[AuditLogs]
(
    [Id] BIGINT IDENTITY(1,1) NOT NULL,
    [SourceService] NVARCHAR(64) NOT NULL,
    [SourceId] BIGINT NOT NULL,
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
CREATE UNIQUE INDEX [UX_AuditLogs_Source] ON dbo.[AuditLogs] ([SourceService], [SourceId]);
END
GO

