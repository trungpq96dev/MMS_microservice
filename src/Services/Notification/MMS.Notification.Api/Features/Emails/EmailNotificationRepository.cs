namespace MMS.Notification.Features.Emails;

public sealed class EmailNotificationRepository : IEmailNotificationRepository
{
    private readonly IUnitOfWork _uow;

    public EmailNotificationRepository(IUnitOfWork uow) => _uow = uow;

    public Task<int> InsertAsync(EmailNotification n, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_EmailNotifications_Insert",
            new
            {
                n.EventType,
                n.EntityType,
                n.EntityId,
                n.ReferenceNo,
                n.DedupKey,
                n.ToAddresses,
                n.Subject,
                n.BodyHtml,
                n.Status,
                n.AttemptCount,
                n.MaxAttempts,
                n.NextAttemptAt,
                n.CreatedByUserId,
                n.CreatedAt
            }, ct);

    public Task<EmailNotification?> GetByIdAsync(int id, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<EmailNotification>(
            "dbo.usp_EmailNotifications_GetById", new { Id = id }, ct);

    public async Task<PagedResult<EmailNotification>> SearchAsync(
        PagedQuery query, EmailNotificationFilter filter, CancellationToken ct = default)
    {
        var parameters = new
        {
            Status     = filter.Status,
            EventType  = filter.EventType,
            EntityType = filter.EntityType,
            EntityId   = filter.EntityId,
            Search     = query.Search,
            SortBy     = query.SortBy,
            SortDesc   = query.SortDescending,
            Offset     = query.Offset,
            PageSize   = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_EmailNotifications_Search", parameters, ct);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<EmailNotification>()).ToList();

        return new PagedResult<EmailNotification>(items, query.Page, query.PageSize, total);
    }

    public async Task<IReadOnlyList<EmailNotification>> GetDueAsync(
        DateTime nowUtc, int take, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<EmailNotification>(
            "dbo.usp_EmailNotifications_GetDue",
            new
            {
                NowUtc        = nowUtc,
                Take          = take,
                PendingStatus = EmailStatuses.Pending,
                FailedStatus  = EmailStatuses.Failed
            }, ct)).ToList();

    public Task MarkSentAsync(int id, DateTime sentAtUtc, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync(
            "dbo.usp_EmailNotifications_MarkSent",
            new { Id = id, SentAtUtc = sentAtUtc, SentStatus = EmailStatuses.Sent }, ct);

    public Task MarkFailedAsync(
        int id, string error, DateTime? nextAttemptUtc, bool dead, CancellationToken ct = default) =>
        _uow.ExecuteSpAsync(
            "dbo.usp_EmailNotifications_MarkFailed",
            new
            {
                Id             = id,
                Error          = error,
                NextAttemptUtc = nextAttemptUtc,
                Status         = dead ? EmailStatuses.Dead : EmailStatuses.Failed,
            }, ct);

    public async Task<bool> RequeueAsync(int id, DateTime nowUtc, CancellationToken ct = default) =>
        await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_EmailNotifications_Requeue",
            new
            {
                Id            = id,
                NowUtc        = nowUtc,
                PendingStatus = EmailStatuses.Pending,
                SentStatus    = EmailStatuses.Sent
            }, ct) > 0;

    public async Task<IReadOnlyList<EmailStatusCount>> CountByStatusAsync(CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<EmailStatusCount>(
            "dbo.usp_EmailNotifications_CountByStatus", cancellationToken: ct)).ToList();

    public async Task SaveDocumentAsync(int emailId, SupplierDocument document, CancellationToken ct = default)
    {
        if (emailId > 0)
        {
            await _uow.ExecuteAsync(
                "INSERT INTO dbo.EmailDocuments (EmailId, Payload) VALUES (@emailId, @payload);",
                new { emailId, payload = System.Text.Json.JsonSerializer.Serialize(document) }, ct);
        }
    }

    public async Task<SupplierDocument?> GetDocumentAsync(int emailId, CancellationToken ct = default) =>
        await _uow.QueryFirstOrDefaultAsync<string?>(
            "SELECT Payload FROM dbo.EmailDocuments WHERE EmailId = @emailId;", new { emailId }, ct) is { } payload
            ? System.Text.Json.JsonSerializer.Deserialize<SupplierDocument>(payload)
            : null;
}
