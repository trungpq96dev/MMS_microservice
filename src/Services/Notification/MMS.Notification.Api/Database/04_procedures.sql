/* Stored procedure, tach tu ban monolith. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE dbo.usp_EmailNotifications_CountByStatus
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Status, COUNT(1) AS [Count]
    FROM   dbo.EmailNotifications
    GROUP BY Status;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_EmailNotifications_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, EventType, EntityType, EntityId, ReferenceNo, DedupKey,
           ToAddresses, Subject, BodyHtml, Status, AttemptCount, MaxAttempts,
           NextAttemptAt, LastError, SentAt, CreatedByUserId, CreatedAt,
           UpdatedAt, RowVersion
    FROM dbo.EmailNotifications
    WHERE Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_EmailNotifications_GetDue
    @NowUtc        DATETIME2(3),
    @Take          INT,
    @PendingStatus NVARCHAR(16),
    @FailedStatus  NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (@Take) Id, EventType, EntityType, EntityId, ReferenceNo, DedupKey,
           ToAddresses, Subject, BodyHtml, Status, AttemptCount, MaxAttempts,
           NextAttemptAt, LastError, SentAt, CreatedByUserId, CreatedAt,
           UpdatedAt, RowVersion
    FROM dbo.EmailNotifications
    WHERE Status IN (@PendingStatus, @FailedStatus)
      AND (NextAttemptAt IS NULL OR NextAttemptAt <= @NowUtc)
    ORDER BY Id;
END
GO

/* ===================================================== EMAIL NOTIFICATIONS == */

CREATE OR ALTER PROCEDURE dbo.usp_EmailNotifications_Insert
    @EventType       NVARCHAR(64),
    @EntityType      NVARCHAR(64),
    @EntityId        INT            = NULL,
    @ReferenceNo     NVARCHAR(64)   = NULL,
    @DedupKey        NVARCHAR(128)  = NULL,
    @ToAddresses     NVARCHAR(1024),
    @Subject         NVARCHAR(256),
    @BodyHtml        NVARCHAR(MAX),
    @Status          NVARCHAR(16),
    @AttemptCount    INT,
    @MaxAttempts     INT,
    @NextAttemptAt   DATETIME2(3)   = NULL,
    @CreatedByUserId INT            = NULL,
    @CreatedAt       DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM dbo.EmailNotifications
               WHERE DedupKey IS NOT NULL AND DedupKey = @DedupKey)
    BEGIN
        SELECT 0;
        RETURN;
    END

    INSERT INTO dbo.EmailNotifications
        (EventType, EntityType, EntityId, ReferenceNo, DedupKey,
         ToAddresses, Subject, BodyHtml, Status, AttemptCount, MaxAttempts,
         NextAttemptAt, CreatedByUserId, CreatedAt)
    OUTPUT INSERTED.Id
    VALUES
        (@EventType, @EntityType, @EntityId, @ReferenceNo, @DedupKey,
         @ToAddresses, @Subject, @BodyHtml, @Status, @AttemptCount, @MaxAttempts,
         @NextAttemptAt, @CreatedByUserId, @CreatedAt);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_EmailNotifications_MarkFailed
    @Id             INT,
    @Error          NVARCHAR(MAX),
    @NextAttemptUtc DATETIME2(3) = NULL,
    @Status         NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.EmailNotifications
    SET    Status        = @Status,
           AttemptCount  = AttemptCount + 1,
           NextAttemptAt = @NextAttemptUtc,
           LastError     = LEFT(@Error, 1024),
           UpdatedAt     = SYSUTCDATETIME()
    WHERE  Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_EmailNotifications_MarkSent
    @Id         INT,
    @SentAtUtc  DATETIME2(3),
    @SentStatus NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.EmailNotifications
    SET    Status        = @SentStatus,
           SentAt        = @SentAtUtc,
           AttemptCount  = AttemptCount + 1,
           NextAttemptAt = NULL,
           LastError     = NULL,
           UpdatedAt     = @SentAtUtc
    WHERE  Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_EmailNotifications_Requeue
    @Id            INT,
    @NowUtc        DATETIME2(3),
    @PendingStatus NVARCHAR(16),
    @SentStatus    NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.EmailNotifications
    SET    Status        = @PendingStatus,
           NextAttemptAt = NULL,
           AttemptCount  = 0,
           LastError     = NULL,
           UpdatedAt     = @NowUtc
    WHERE  Id = @Id AND Status <> @SentStatus;

    SELECT @@ROWCOUNT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_EmailNotifications_Search
    @Status     NVARCHAR(16)  = NULL,
    @EventType  NVARCHAR(64)  = NULL,
    @EntityType NVARCHAR(64)  = NULL,
    @EntityId   INT           = NULL,
    @Search     NVARCHAR(200) = NULL,
    @SortBy     NVARCHAR(64)  = NULL,
    @SortDesc   BIT           = 0,
    @Offset     INT           = 0,
    @PageSize   INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Trimmed NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Like    NVARCHAR(204) = CASE WHEN @Trimmed IS NULL THEN NULL ELSE N'%' + @Trimmed + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'createdat', N'sentat', N'status', N'eventtype')
        SET @SortKey = N'createdat';

    SELECT COUNT(1)
    FROM dbo.EmailNotifications
    WHERE (@Status     IS NULL OR Status     = @Status)
      AND (@EventType  IS NULL OR EventType  = @EventType)
      AND (@EntityType IS NULL OR EntityType = @EntityType)
      AND (@EntityId   IS NULL OR EntityId   = @EntityId)
      AND (@Trimmed    IS NULL OR Subject LIKE @Like OR ReferenceNo LIKE @Like OR ToAddresses LIKE @Like);

    SELECT Id, EventType, EntityType, EntityId, ReferenceNo, DedupKey,
           ToAddresses, Subject, N'' AS BodyHtml, Status, AttemptCount, MaxAttempts,
           NextAttemptAt, LastError, SentAt, CreatedByUserId, CreatedAt,
           UpdatedAt, RowVersion
    FROM dbo.EmailNotifications
    WHERE (@Status     IS NULL OR Status     = @Status)
      AND (@EventType  IS NULL OR EventType  = @EventType)
      AND (@EntityType IS NULL OR EntityType = @EntityType)
      AND (@EntityId   IS NULL OR EntityId   = @EntityId)
      AND (@Trimmed    IS NULL OR Subject LIKE @Like OR ReferenceNo LIKE @Like OR ToAddresses LIKE @Like)
    ORDER BY
        CASE WHEN @SortKey = N'createdat' AND @SortDesc = 0 THEN CreatedAt END ASC,
        CASE WHEN @SortKey = N'createdat' AND @SortDesc = 1 THEN CreatedAt END DESC,
        CASE WHEN @SortKey = N'sentat'    AND @SortDesc = 0 THEN SentAt    END ASC,
        CASE WHEN @SortKey = N'sentat'    AND @SortDesc = 1 THEN SentAt    END DESC,
        CASE WHEN @SortKey = N'status'    AND @SortDesc = 0 THEN Status    END ASC,
        CASE WHEN @SortKey = N'status'    AND @SortDesc = 1 THEN Status    END DESC,
        CASE WHEN @SortKey = N'eventtype' AND @SortDesc = 0 THEN EventType END ASC,
        CASE WHEN @SortKey = N'eventtype' AND @SortDesc = 1 THEN EventType END DESC,
        Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

