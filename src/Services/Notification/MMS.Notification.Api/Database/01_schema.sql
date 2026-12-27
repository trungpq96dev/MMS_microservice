/* Hang doi email. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.EmailNotifications','U') IS NULL
BEGIN
CREATE TABLE dbo.[EmailNotifications]
(
    [Id] INT IDENTITY(1,1) NOT NULL,
    [EventType] NVARCHAR(64) NOT NULL,
    [EntityType] NVARCHAR(64) NOT NULL,
    [EntityId] INT NULL,
    [ReferenceNo] NVARCHAR(64) NULL,
    [DedupKey] NVARCHAR(128) NULL,
    [ToAddresses] NVARCHAR(1024) NOT NULL,
    [Subject] NVARCHAR(256) NOT NULL,
    [BodyHtml] NVARCHAR(MAX) NOT NULL,
    [Status] NVARCHAR(16) NOT NULL,
    [AttemptCount] INT NOT NULL CONSTRAINT [DF_EmailNotifications_Attempt] DEFAULT ((0)),
    [MaxAttempts] INT NOT NULL CONSTRAINT [DF_EmailNotifications_MaxAtt] DEFAULT ((5)),
    [NextAttemptAt] DATETIME2(3) NULL,
    [LastError] NVARCHAR(1024) NULL,
    [SentAt] DATETIME2(3) NULL,
    [CreatedByUserId] INT NULL,
    [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_EmailNotifications_Created] DEFAULT (sysutcdatetime()),
    [UpdatedAt] DATETIME2(3) NULL,
    [RowVersion] ROWVERSION NOT NULL,
    CONSTRAINT [PK_EmailNotifications] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_EmailNotifications_Status] CHECK ([Status]=N'Dead' OR [Status]=N'Failed' OR [Status]=N'Sent' OR [Status]=N'Pending'),
    CONSTRAINT [CK_EmailNotifications_Attempt] CHECK ([AttemptCount]>=(0))
);
CREATE INDEX [IX_EmailNotifications_Queue] ON dbo.[EmailNotifications] ([NextAttemptAt], [Id]) INCLUDE ([Status]) WHERE ([Status] IN (N'Pending', N'Failed'));
CREATE UNIQUE INDEX [UX_EmailNotifications_DedupKey] ON dbo.[EmailNotifications] ([DedupKey]) WHERE ([DedupKey] IS NOT NULL);
CREATE INDEX [IX_EmailNotifications_Entity] ON dbo.[EmailNotifications] ([EntityType], [EntityId]) INCLUDE ([EventType], [Status], [CreatedAt]);
END
GO

/* Chung tu kem theo thu gui NCC, de dung tem QR luc gui. */
IF OBJECT_ID('dbo.EmailDocuments','U') IS NULL
CREATE TABLE dbo.EmailDocuments
(
    EmailId INT           NOT NULL CONSTRAINT PK_EmailDocuments PRIMARY KEY
                          CONSTRAINT FK_EmailDocuments_Email REFERENCES dbo.EmailNotifications (Id),
    Payload NVARCHAR(MAX) NOT NULL
);
GO

