using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MMS.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MMS.BuildingBlocks;

/// <summary>
/// Topic exchange bền + quorum queue. Publish dùng confirm và mandatory: event
/// không có queue nào nhận sẽ báo lỗi và nằm lại Outbox, không biến mất âm thầm.
/// </summary>
public sealed class RabbitMqTransport(
    IOptions<MessagingOptions> options, ILogger<RabbitMqTransport> logger) : IMessageTransport, IAsyncDisposable
{
    private const string Exchange   = "mms.events";
    private const string DeadLetter = "mms.dlx";

    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly SemaphoreSlim _publishLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _publishChannel;

    public async Task PublishAsync(MessageEnvelope message, CancellationToken ct)
    {
        await _publishLock.WaitAsync(ct);
        try
        {
            if (_publishChannel is not { IsOpen: true })
            {
                var connection = await ConnectAsync(ct);
                _publishChannel = await connection.CreateChannelAsync(
                    new CreateChannelOptions(
                        publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
            }

            await _publishChannel.BasicPublishAsync(
                Exchange, message.RoutingKey, mandatory: true,
                new BasicProperties
                {
                    Persistent  = true,
                    MessageId   = message.MessageId.ToString(),
                    ContentType = "application/json"
                },
                JsonSerializer.SerializeToUtf8Bytes(message), ct);
        }
        finally
        {
            _publishLock.Release();
        }
    }

    public async Task ConsumeAsync(
        string queue, Func<MessageEnvelope, CancellationToken, Task> handler, CancellationToken ct)
    {
        var connection = await ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.BasicQosAsync(0, 16, false, ct);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var message = JsonSerializer.Deserialize<MessageEnvelope>(Encoding.UTF8.GetString(delivery.Body.Span))
                              ?? throw new JsonException("Message rỗng.");
                await handler(message, ct);
                await channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Xử lý {RoutingKey} lỗi; giao lại.", delivery.RoutingKey);
                // Giãn nhịp để lỗi tạm thời không đốt hết delivery-limit trong tích tắc.
                await Task.Delay(1000, ct);
                await channel.BasicNackAsync(delivery.DeliveryTag, false, requeue: true, ct);
            }
        };

        await channel.BasicConsumeAsync(queue, autoAck: false, consumer, ct);
        logger.LogInformation("Đang nghe queue {Queue} trên RabbitMQ.", queue);

        while (channel.IsOpen)
        {
            await Task.Delay(2000, ct);
        }

        throw new InvalidOperationException("Channel RabbitMQ đã đóng.");
    }

    public async Task<bool> IsHealthyAsync(CancellationToken ct)
    {
        try { return (await ConnectAsync(ct)).IsOpen; }
        catch { return false; }
    }

    private async Task<IConnection> ConnectAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true } open)
        {
            return open;
        }

        await _connectLock.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true } ready)
            {
                return ready;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            var o = options.Value;
            var factory = new ConnectionFactory
            {
                HostName = o.RabbitHost, Port = o.RabbitPort,
                UserName = o.RabbitUserName, Password = o.RabbitPassword,
                // ConsumerWorker và Outbox tự nối lại; một cơ chế là đủ.
                AutomaticRecoveryEnabled = false
            };

            var connection = await factory.CreateConnectionAsync(ct);
            await DeclareTopologyAsync(connection, o.MaxDeliveries, ct);
            return _connection = connection;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private static async Task DeclareTopologyAsync(IConnection connection, int maxDeliveries, CancellationToken ct)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(DeadLetter, ExchangeType.Direct, durable: true, cancellationToken: ct);

        foreach (var (queue, routingKeys) in EventTopology.Subscriptions)
        {
            await channel.QueueDeclareAsync(queue + ".dlq", durable: true, exclusive: false, autoDelete: false,
                cancellationToken: ct);
            await channel.QueueBindAsync(queue + ".dlq", DeadLetter, queue, cancellationToken: ct);

            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false,
                new Dictionary<string, object?>
                {
                    ["x-queue-type"]              = "quorum",
                    ["x-delivery-limit"]          = maxDeliveries,
                    ["x-dead-letter-exchange"]    = DeadLetter,
                    ["x-dead-letter-routing-key"] = queue
                }, cancellationToken: ct);

            foreach (var key in routingKeys)
            {
                await channel.QueueBindAsync(queue, Exchange, key, cancellationToken: ct);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_publishChannel is not null) { await _publishChannel.DisposeAsync(); }
        if (_connection is not null) { await _connection.DisposeAsync(); }
    }
}
