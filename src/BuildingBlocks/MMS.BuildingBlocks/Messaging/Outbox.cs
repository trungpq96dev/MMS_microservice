using System.Diagnostics;
using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MMS.Contracts;

namespace MMS.BuildingBlocks;

public static class MessagingDiagnostics
{
    public static readonly ActivitySource Source = new("MMS.Messaging");
}

public sealed class Outbox(IUnitOfWork uow, IDateTimeProvider clock) : IOutbox
{
    public async Task EnqueueAsync<T>(T integrationEvent, CancellationToken ct = default) where T : IIntegrationEvent
    {
        if (!uow.HasActiveTransaction)
        {
            throw new InvalidOperationException(
                "Outbox phải được ghi cùng transaction với thay đổi nghiệp vụ.");
        }

        await uow.ExecuteAsync(
            """
            INSERT INTO dbo.OutboxMessages (MessageId, RoutingKey, Payload, TraceParent, OccurredAt)
            VALUES (@MessageId, @RoutingKey, @Payload, @TraceParent, @OccurredAt);
            """,
            new
            {
                MessageId   = Guid.CreateVersion7(),
                T.RoutingKey,
                Payload     = JsonSerializer.Serialize(integrationEvent, JsonSerializerOptions.Web),
                TraceParent = Activity.Current?.Id,
                OccurredAt  = clock.UtcNow
            }, ct);
    }
}

/// <summary>
/// Đẩy Outbox lên broker theo thứ tự. READPAST cho phép nhiều instance cùng chạy.
/// Chết giữa lúc gửi và lúc đánh dấu thì message được gửi lại; Inbox bên nhận lọc trùng.
/// </summary>
public sealed class OutboxPublisherWorker(
    IOptions<DatabaseOptions> database,
    IOptions<MessagingOptions> options,
    IMessageTransport transport,
    ILogger<OutboxPublisherWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var idle = TimeSpan.FromMilliseconds(options.Value.OutboxPollMilliseconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = idle;

            try
            {
                if (await PublishBatchAsync(stoppingToken) == options.Value.OutboxBatchSize)
                {
                    delay = TimeSpan.Zero;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi khi đọc Outbox; thử lại sau.");
                delay = TimeSpan.FromSeconds(5);
            }

            await Task.Delay(delay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task<int> PublishBatchAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(database.Value.ConnectionString);
        await connection.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        var rows = (await connection.QueryAsync<OutboxRow>(new CommandDefinition(
            """
            SELECT TOP (@Take) Id, MessageId, RoutingKey, Payload, TraceParent, OccurredAt, AttemptCount
            FROM dbo.OutboxMessages WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE PublishedAt IS NULL AND (NextAttemptAt IS NULL OR NextAttemptAt <= SYSUTCDATETIME())
            ORDER BY Id;
            """,
            new { Take = options.Value.OutboxBatchSize }, tx, cancellationToken: ct))).ToList();

        var published = 0;

        foreach (var row in rows)
        {
            try
            {
                using var activity = StartActivity("publish " + row.RoutingKey, ActivityKind.Producer, row.TraceParent);

                await transport.PublishAsync(new MessageEnvelope(
                    row.MessageId, row.RoutingKey, row.Payload, row.Id, row.OccurredAt,
                    activity?.Id ?? row.TraceParent), ct);

                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE dbo.OutboxMessages SET PublishedAt = SYSUTCDATETIME(), LastError = NULL WHERE Id = @Id;",
                    new { row.Id }, tx, cancellationToken: ct));

                published++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Chưa gửi được event {RoutingKey} #{Id}.", row.RoutingKey, row.Id);

                await connection.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE dbo.OutboxMessages
                    SET AttemptCount += 1, LastError = LEFT(@Error, 1000),
                        NextAttemptAt = DATEADD(SECOND, @Delay, SYSUTCDATETIME())
                    WHERE Id = @Id;
                    """,
                    new { row.Id, Error = ex.Message, Delay = Math.Min(60, 1 << Math.Min(row.AttemptCount, 6)) },
                    tx, cancellationToken: ct));

                // Broker hỏng thì các dòng sau cũng hỏng: dừng mẻ này.
                break;
            }
        }

        await tx.CommitAsync(ct);
        return published;
    }

    internal static Activity? StartActivity(string name, ActivityKind kind, string? traceParent) =>
        ActivityContext.TryParse(traceParent, null, out var parent)
            ? MessagingDiagnostics.Source.StartActivity(name, kind, parent)
            : MessagingDiagnostics.Source.StartActivity(name, kind);

    private sealed class OutboxRow
    {
        public long Id { get; init; }
        public Guid MessageId { get; init; }
        public string RoutingKey { get; init; } = "";
        public string Payload { get; init; } = "";
        public string? TraceParent { get; init; }
        public DateTime OccurredAt { get; init; }
        public int AttemptCount { get; init; }
    }
}
