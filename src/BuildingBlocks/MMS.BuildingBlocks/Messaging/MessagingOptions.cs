namespace MMS.BuildingBlocks;

public enum MessageTransport
{
    /// <summary>Mặc định, dùng trong Docker và môi trường thật.</summary>
    RabbitMq,

    /// <summary>Cho máy dev không có RabbitMQ. Cùng Outbox/Inbox, chỉ khác đường truyền.</summary>
    RedisStreams
}

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    public MessageTransport Transport { get; set; } = MessageTransport.RabbitMq;

    /// <summary>Queue của service này. Trống thì service chỉ gửi, không nhận.</summary>
    public string? Queue { get; set; }

    public int OutboxPollMilliseconds { get; set; } = 500;
    public int OutboxBatchSize { get; set; } = 50;

    /// <summary>Quá số lần này thì message sang hàng chết (dead letter).</summary>
    public int MaxDeliveries { get; set; } = 10;

    /// <summary>Redis: message nhận mà chưa ack sau ngần này thì giao lại.</summary>
    public int RedeliverAfterMilliseconds { get; set; } = 5000;

    /// <summary>Tiền tố stream trên Redis; test đổi để không đụng nhau.</summary>
    public string StreamPrefix { get; set; } = "mmsms:stream:";

    /// <summary>Phát lại toàn bộ snapshot lúc khởi động, dùng khi thêm service mới.</summary>
    public bool RepublishSnapshots { get; set; }

    public string RabbitHost { get; set; } = "localhost";
    public int RabbitPort { get; set; } = 5672;
    public string RabbitUserName { get; set; } = "guest";
    public string RabbitPassword { get; set; } = "";
}
