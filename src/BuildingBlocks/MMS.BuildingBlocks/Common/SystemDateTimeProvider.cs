namespace MMS.BuildingBlocks;

/// <summary>Thời gian thực, luôn UTC. Test thay bằng bản giả để kiểm tra hết hạn.</summary>
public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}
