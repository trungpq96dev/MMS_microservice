using MMS.Contracts;

namespace MMS.BuildingBlocks;

/// <summary>
/// Message trên đường truyền. Sequence là Id của dòng Outbox bên gửi: tăng dần
/// theo từng service nên bên nhận dùng nó để bỏ qua event cũ đến muộn.
/// </summary>
public sealed record MessageEnvelope(
    Guid MessageId, string RoutingKey, string Payload, long Sequence, DateTime OccurredAt, string? TraceParent);

public interface IMessageTransport
{
    /// <summary>Trả về khi broker đã nhận chắc chắn; ném lỗi nếu không.</summary>
    Task PublishAsync(MessageEnvelope message, CancellationToken ct);

    /// <summary>Chạy tới khi bị hủy hoặc mất kết nối. Handler ném lỗi thì message được giao lại.</summary>
    Task ConsumeAsync(string queue, Func<MessageEnvelope, CancellationToken, Task> handler, CancellationToken ct);

    Task<bool> IsHealthyAsync(CancellationToken ct);
}

public interface IOutbox
{
    /// <summary>Ghi event trong transaction hiện tại. Không có transaction thì từ chối.</summary>
    Task EnqueueAsync<T>(T integrationEvent, CancellationToken ct = default) where T : IIntegrationEvent;
}

public sealed class MessageContext(MessageEnvelope envelope)
{
    private readonly List<Func<Task>> _afterCommit = [];

    public long Sequence => envelope.Sequence;

    /// <summary>Việc chỉ được làm khi dữ liệu đã commit, ví dụ xóa cache.</summary>
    public void OnCommitted(Func<Task> action) => _afterCommit.Add(action);

    internal async Task RunAfterCommitAsync()
    {
        foreach (var action in _afterCommit)
        {
            await action();
        }
    }
}

public interface IIntegrationEventHandler<in T> where T : IIntegrationEvent
{
    /// <summary>Chạy trong transaction của Inbox.</summary>
    Task HandleAsync(T integrationEvent, MessageContext context, CancellationToken ct);
}

/// <summary>Phát toàn bộ dữ liệu gốc một lần, để service khác có bản sao ban đầu.</summary>
public interface ISnapshotSource
{
    string Name { get; }
    Task PublishAsync(CancellationToken ct);
}
