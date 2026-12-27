/* Outbox (ben gui) va Inbox (ben nhan). */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.OutboxMessages','U') IS NULL
BEGIN
CREATE TABLE dbo.OutboxMessages
(
    Id            BIGINT           IDENTITY(1,1) NOT NULL,
    MessageId     UNIQUEIDENTIFIER NOT NULL,
    RoutingKey    NVARCHAR(128)    NOT NULL,
    Payload       NVARCHAR(MAX)    NOT NULL,
    TraceParent   NVARCHAR(64)     NULL,
    OccurredAt    DATETIME2(3)     NOT NULL,
    PublishedAt   DATETIME2(3)     NULL,
    AttemptCount  INT              NOT NULL CONSTRAINT DF_OutboxMessages_Attempt DEFAULT (0),
    NextAttemptAt DATETIME2(3)     NULL,
    LastError     NVARCHAR(1000)   NULL,
    CONSTRAINT PK_OutboxMessages PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_OutboxMessages_MessageId UNIQUE (MessageId)
);
CREATE INDEX IX_OutboxMessages_Pending ON dbo.OutboxMessages (Id) WHERE PublishedAt IS NULL;
END
GO

IF OBJECT_ID('dbo.InboxMessages','U') IS NULL
CREATE TABLE dbo.InboxMessages
(
    MessageId   UNIQUEIDENTIFIER NOT NULL,
    RoutingKey  NVARCHAR(128)    NOT NULL,
    ProcessedAt DATETIME2(3)     NOT NULL CONSTRAINT DF_InboxMessages_At DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_InboxMessages PRIMARY KEY CLUSTERED (MessageId)
);
GO

/* Danh dau cac lan phat snapshot da chay, de service moi co du lieu ban dau. */
IF OBJECT_ID('dbo.PublishedSnapshots','U') IS NULL
CREATE TABLE dbo.PublishedSnapshots
(
    Name        NVARCHAR(64) NOT NULL CONSTRAINT PK_PublishedSnapshots PRIMARY KEY,
    PublishedAt DATETIME2(3) NOT NULL CONSTRAINT DF_PublishedSnapshots_At DEFAULT (SYSUTCDATETIME())
);
GO
