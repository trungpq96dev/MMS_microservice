namespace MMS.BuildingBlocks;

/// <summary>Nguồn thời gian; tách ra để test được các luồng hết hạn claim/token.</summary>
public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}
