/* Stored procedure, tach tu ban monolith. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE dbo.usp_AuditLogs_Search
    @EntityType NVARCHAR(64)  = NULL,
    @EntityId   NVARCHAR(64)  = NULL,
    @Action     NVARCHAR(64)  = NULL,
    @UserId     INT           = NULL,
    @FromUtc    DATETIME2(3)  = NULL,
    @ToUtc      DATETIME2(3)  = NULL,
    @Search     NVARCHAR(200) = NULL,
    @SortBy     NVARCHAR(64)  = NULL,
    @SortDesc   BIT           = 1,
    @Offset     INT           = 0,
    @PageSize   INT           = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TrimmedEntityType NVARCHAR(64)  = NULLIF(LTRIM(RTRIM(@EntityType)), N'');
    DECLARE @TrimmedEntityId   NVARCHAR(64)  = NULLIF(LTRIM(RTRIM(@EntityId)), N'');
    DECLARE @TrimmedAction     NVARCHAR(64)  = NULLIF(LTRIM(RTRIM(@Action)), N'');
    DECLARE @TrimmedSearch     NVARCHAR(200) = NULLIF(LTRIM(RTRIM(@Search)), N'');
    DECLARE @Like              NVARCHAR(204) = CASE WHEN @TrimmedSearch IS NULL THEN NULL ELSE N'%' + @TrimmedSearch + N'%' END;

    DECLARE @SortKey NVARCHAR(64) = LOWER(LTRIM(RTRIM(ISNULL(@SortBy, N''))));
    IF @SortKey NOT IN (N'createdat', N'action', N'entitytype', N'username')
        SET @SortKey = N'createdat';

    SELECT COUNT(1)
    FROM dbo.AuditLogs a
    WHERE (@TrimmedEntityType IS NULL OR a.EntityType = @TrimmedEntityType)
      AND (@TrimmedEntityId   IS NULL OR a.EntityId   = @TrimmedEntityId)
      AND (@TrimmedAction     IS NULL OR a.Action     = @TrimmedAction)
      AND (@UserId            IS NULL OR a.UserId     = @UserId)
      AND (@FromUtc           IS NULL OR a.CreatedAt >= @FromUtc)
      AND (@ToUtc             IS NULL OR a.CreatedAt <  @ToUtc)
      AND (@TrimmedSearch     IS NULL OR a.Description LIKE @Like OR a.UserName LIKE @Like);

    /* Chon ma cua trang nay truoc, roi moi lay cot rong va bang phu cho dung so dong do.
       Lam mot lan thi moi phieu trong bang deu phai join va sap xep, cham dan theo so phieu. */
    DECLARE @Page TABLE (Ord INT IDENTITY(1,1) PRIMARY KEY, Id BIGINT NOT NULL);

    INSERT INTO @Page (Id)
    SELECT a.Id
    FROM dbo.AuditLogs a
    WHERE (@TrimmedEntityType IS NULL OR a.EntityType = @TrimmedEntityType)
      AND (@TrimmedEntityId   IS NULL OR a.EntityId   = @TrimmedEntityId)
      AND (@TrimmedAction     IS NULL OR a.Action     = @TrimmedAction)
      AND (@UserId            IS NULL OR a.UserId     = @UserId)
      AND (@FromUtc           IS NULL OR a.CreatedAt >= @FromUtc)
      AND (@ToUtc             IS NULL OR a.CreatedAt <  @ToUtc)
      AND (@TrimmedSearch     IS NULL OR a.Description LIKE @Like OR a.UserName LIKE @Like)
    ORDER BY
        CASE WHEN @SortKey = N'createdat'  AND @SortDesc = 0 THEN a.CreatedAt  END ASC,
        CASE WHEN @SortKey = N'createdat'  AND @SortDesc = 1 THEN a.CreatedAt  END DESC,
        CASE WHEN @SortKey = N'action'     AND @SortDesc = 0 THEN a.Action     END ASC,
        CASE WHEN @SortKey = N'action'     AND @SortDesc = 1 THEN a.Action     END DESC,
        CASE WHEN @SortKey = N'entitytype' AND @SortDesc = 0 THEN a.EntityType END ASC,
        CASE WHEN @SortKey = N'entitytype' AND @SortDesc = 1 THEN a.EntityType END DESC,
        CASE WHEN @SortKey = N'username'   AND @SortDesc = 0 THEN a.UserName   END ASC,
        CASE WHEN @SortKey = N'username'   AND @SortDesc = 1 THEN a.UserName   END DESC,
        a.Id DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT a.Id, a.UserId, a.UserName, a.Action, a.EntityType, a.EntityId,
           a.OldValue, a.NewValue, a.DeviceId, a.IPAddress, a.Description,
           a.CorrelationId, a.CreatedAt
    FROM @Page p
    JOIN dbo.AuditLogs a ON a.Id = p.Id
    ORDER BY p.Ord;
END
GO

