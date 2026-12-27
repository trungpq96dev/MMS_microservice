namespace MMS.BuildingBlocks;

/// <summary>
/// Gắn correlation id vào log scope và trả lại qua response header; đồng thời gắn
/// X-Affected-Rows khi request có phát sinh Create/Edit/Delete/Merge để UI thông báo chính xác.
/// </summary>
public sealed class RequestContextMiddleware
{
    public const string AffectedRowsHeader = "X-Affected-Rows";

    private readonly RequestDelegate _next;
    private readonly ILogger<RequestContextMiddleware> _logger;

    public RequestContextMiddleware(RequestDelegate next, ILogger<RequestContextMiddleware> logger)
    {
        _next   = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ICurrentUser currentUser, IUnitOfWork uow)
    {
        var correlationId = currentUser.CorrelationId;

        context.Response.Headers[HttpCurrentUser.CorrelationIdHeader] = correlationId.ToString();

        context.Response.OnStarting(() =>
        {
            if (uow.AffectedRows > 0 && !context.Response.Headers.ContainsKey(AffectedRowsHeader))
            {
                context.Response.Headers[AffectedRowsHeader] = uow.AffectedRows.ToString();
            }
            return Task.CompletedTask;
        });

        using (_logger.BeginScope(new Dictionary<string, object?>
               {
                   ["CorrelationId"] = correlationId,
                   ["UserName"]      = currentUser.UserName,
                   ["DeviceId"]      = currentUser.DeviceId
               }))
        {
            await _next(context);
        }
    }
}
