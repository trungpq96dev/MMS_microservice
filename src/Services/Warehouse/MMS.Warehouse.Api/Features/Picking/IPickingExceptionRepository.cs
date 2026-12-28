namespace MMS.Warehouse.Features.Picking;

public interface IPickingExceptionRepository
{

    Task<int> InsertPickingExceptionAsync(
        int? issueRequestId,
        string? requestNumber,
        string? packageNumber,
        string exceptionType,
        string errorCode,
        string message,
        int? userId,
        string? deviceId,
        string? ipAddress,
        DateTime createdAt,
        CancellationToken ct = default);

    Task<IReadOnlyList<PickingExceptionLogDto>> GetPickingExceptionsByRequestAsync(
        int issueRequestId, CancellationToken ct = default);
}
