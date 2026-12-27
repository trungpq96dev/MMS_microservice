using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MMS.Contracts;

namespace MMS.BuildingBlocks;

/// <summary>Nối routing key với kiểu event và handler của nó.</summary>
public sealed class EventSubscription
{
    public required string RoutingKey { get; init; }
    public required Func<IServiceProvider, string, MessageContext, CancellationToken, Task> Invoke { get; init; }

    public static EventSubscription For<T>() where T : IIntegrationEvent => new()
    {
        RoutingKey = T.RoutingKey,
        Invoke = (services, payload, context, ct) =>
        {
            var message = JsonSerializer.Deserialize<T>(payload, JsonSerializerOptions.Web)
                          ?? throw new JsonException($"Payload rỗng cho {T.RoutingKey}.");
            return services.GetRequiredService<IIntegrationEventHandler<T>>().HandleAsync(message, context, ct);
        }
    };
}

/// <summary>
/// Xử lý một message đúng một lần: dòng Inbox và thay đổi dữ liệu nằm chung
/// transaction, nên message lặp không tác động lần hai.
/// </summary>
public sealed class InboxDispatcher(
    IServiceScopeFactory scopes,
    IEnumerable<EventSubscription> subscriptions,
    ILogger<InboxDispatcher> logger)
{
    private readonly Dictionary<string, EventSubscription> _byKey = subscriptions.ToDictionary(s => s.RoutingKey);

    /// <returns>true nếu xử lý, false nếu là message lặp hoặc không ai nghe.</returns>
    public async Task<bool> DispatchAsync(MessageEnvelope message, CancellationToken ct)
    {
        if (!_byKey.TryGetValue(message.RoutingKey, out var subscription))
        {
            logger.LogWarning("Không có handler cho {RoutingKey}; bỏ qua.", message.RoutingKey);
            return false;
        }

        using var activity = OutboxPublisherWorker.StartActivity(
            "consume " + message.RoutingKey, ActivityKind.Consumer, message.TraceParent);

        await using var scope = scopes.CreateAsyncScope();
        var uow     = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var context = new MessageContext(message);

        var handled = await uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var inserted = await uow.ExecuteAsync(
                """
                INSERT INTO dbo.InboxMessages (MessageId, RoutingKey)
                SELECT @MessageId, @RoutingKey
                WHERE NOT EXISTS (SELECT 1 FROM dbo.InboxMessages WITH (UPDLOCK, HOLDLOCK) WHERE MessageId = @MessageId);
                """,
                new { message.MessageId, message.RoutingKey }, innerCt);

            if (inserted == 0)
            {
                return false;
            }

            await subscription.Invoke(scope.ServiceProvider, message.Payload, context, innerCt);
            return true;
        }, cancellationToken: ct);

        if (handled)
        {
            await context.RunAfterCommitAsync();
        }

        return handled;
    }
}

public sealed class ConsumerWorker(
    IOptions<MessagingOptions> options,
    IMessageTransport transport,
    InboxDispatcher dispatcher,
    ILogger<ConsumerWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.Queue))
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await transport.ConsumeAsync(options.Value.Queue, dispatcher.DispatchAsync, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Mất kết nối tới queue {Queue} ({Error}); thử lại sau 3 giây.",
                    options.Value.Queue, ex.Message);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await Task.Delay(3000, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
