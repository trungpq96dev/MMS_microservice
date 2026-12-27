using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MMS.Contracts;
using StackExchange.Redis;

namespace MMS.BuildingBlocks;

/// <summary>
/// Đường truyền cho máy dev không có RabbitMQ. Mỗi queue là một stream có
/// consumer group; message lỗi được claim lại và quá hạn thì sang stream .dlq.
/// Chỉ dùng lệnh có từ Redis 5.
/// </summary>
public sealed class RedisStreamsTransport(
    RedisConnectionProvider redis,
    IOptions<MessagingOptions> options,
    ILogger<RedisStreamsTransport> logger) : IMessageTransport
{
    private const string Field = "m";
    private const string Group = "service";
    private readonly string _consumer = $"{Environment.MachineName}-{Guid.NewGuid():N}";

    public async Task PublishAsync(MessageEnvelope message, CancellationToken ct)
    {
        var db      = await DatabaseAsync(ct);
        var payload = JsonSerializer.Serialize(message);
        var routed  = false;

        foreach (var (queue, keys) in EventTopology.Subscriptions)
        {
            if (keys.Contains(message.RoutingKey))
            {
                await db.StreamAddAsync(StreamKey(queue), Field, payload);
                routed = true;
            }
        }

        if (!routed)
        {
            throw new InvalidOperationException($"Không queue nào nhận {message.RoutingKey}.");
        }
    }

    public async Task ConsumeAsync(
        string queue, Func<MessageEnvelope, CancellationToken, Task> handler, CancellationToken ct)
    {
        var db  = await DatabaseAsync(ct);
        var key = StreamKey(queue);

        try
        {
            await db.StreamCreateConsumerGroupAsync(key, Group, StreamPosition.Beginning, createStream: true);
        }
        catch (RedisServerException ex) when (ex.Message.StartsWith("BUSYGROUP", StringComparison.Ordinal))
        {
            // Group đã có từ lần chạy trước.
        }

        logger.LogInformation("Đang nghe stream {Stream} trên Redis.", key);

        while (!ct.IsCancellationRequested)
        {
            var entries = await db.StreamReadGroupAsync(key, Group, _consumer, StreamPosition.NewMessages, 16);

            foreach (var entry in entries)
            {
                await ProcessAsync(db, key, entry, handler, ct);
            }

            await ReclaimAsync(db, key, handler, ct);

            if (entries.Length == 0)
            {
                await Task.Delay(200, ct);
            }
        }
    }

    public async Task<bool> IsHealthyAsync(CancellationToken ct) => await redis.CheckHealthAsync(ct) == "ok";

    private async Task ReclaimAsync(
        IDatabase db, string key, Func<MessageEnvelope, CancellationToken, Task> handler, CancellationToken ct)
    {
        var minIdle = options.Value.RedeliverAfterMilliseconds;
        var pending = (await db.StreamPendingMessagesAsync(key, Group, 16, RedisValue.Null))
            .Where(p => p.IdleTimeInMilliseconds >= minIdle)
            .ToList();

        foreach (var item in pending)
        {
            var claimed = await db.StreamClaimAsync(key, Group, _consumer, minIdle, [item.MessageId]);

            foreach (var entry in claimed)
            {
                if (item.DeliveryCount >= options.Value.MaxDeliveries)
                {
                    await db.StreamAddAsync(key + ".dlq", Field, entry[Field]);
                    await CompleteAsync(db, key, entry.Id);
                    logger.LogError("Message {Id} trên {Stream} lỗi quá {Max} lần; chuyển sang dlq.",
                        entry.Id, key, options.Value.MaxDeliveries);
                    continue;
                }

                await ProcessAsync(db, key, entry, handler, ct);
            }
        }
    }

    private async Task ProcessAsync(
        IDatabase db, string key, StreamEntry entry,
        Func<MessageEnvelope, CancellationToken, Task> handler, CancellationToken ct)
    {
        try
        {
            var message = JsonSerializer.Deserialize<MessageEnvelope>(entry[Field].ToString())
                          ?? throw new JsonException("Message rỗng.");
            await handler(message, ct);
            await CompleteAsync(db, key, entry.Id);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is not RedisException)
        {
            // Không ack: message nằm lại danh sách chờ và được claim ở vòng sau.
            logger.LogError(ex, "Xử lý message {Id} trên {Stream} lỗi; sẽ giao lại.", entry.Id, key);
        }
    }

    private static async Task CompleteAsync(IDatabase db, string key, RedisValue id)
    {
        await db.StreamAcknowledgeAsync(key, Group, id);
        await db.StreamDeleteAsync(key, [id]);
    }

    private async Task<IDatabase> DatabaseAsync(CancellationToken ct) =>
        await redis.GetDatabaseAsync(ct) ?? throw new InvalidOperationException("Redis chưa sẵn sàng.");

    private string StreamKey(string queue) => options.Value.StreamPrefix + queue;
}
