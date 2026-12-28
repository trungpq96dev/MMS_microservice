namespace MMS.Warehouse.Features.Picking;

public sealed class PickingExceptionRepository(
    IUnitOfWork uow)
    : IPickingExceptionRepository
{
    private readonly IUnitOfWork _uow = uow;

    public Task<int> InsertPickingExceptionAsync(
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
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_PickingExceptions_Insert",
            new
            {
                IssueRequestId = issueRequestId,
                RequestNumber  = requestNumber,
                PackageNumber  = packageNumber,
                ExceptionType  = exceptionType,
                ErrorCode      = errorCode,
                Message        = message,
                UserId         = userId,
                DeviceId       = deviceId,
                IPAddress      = ipAddress,
                CreatedAt      = createdAt,
            }, ct);

    public async Task<IReadOnlyList<PickingExceptionLogDto>> GetPickingExceptionsByRequestAsync(
        int issueRequestId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<PickingExceptionLogDto>(
            "dbo.usp_PickingExceptions_GetByRequest",
            new { IssueRequestId = issueRequestId }, ct)];
}
