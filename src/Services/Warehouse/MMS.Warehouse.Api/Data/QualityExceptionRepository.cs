namespace MMS.Warehousing;

public sealed class QualityExceptionRepository : IQualityExceptionRepository
{
    private readonly IUnitOfWork _uow;

    public QualityExceptionRepository(IUnitOfWork uow) => _uow = uow;

    public Task<int> InsertDiscrepancyAsync(
        string sourceType,
        int sourceId,
        string sourceNumber,
        int? sourceDetailId,
        int materialId,
        int warehouseId,
        int? packageId,
        decimal expectedQuantity,
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        decimal damagedQuantity,
        string reason,
        int recordedByUserId,
        string? deviceId,
        DateTime createdAt,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_ReceivingDiscrepancies_Insert",
            new
            {
                SourceType       = sourceType,
                SourceId         = sourceId,
                SourceNumber     = sourceNumber,
                SourceDetailId   = sourceDetailId,
                MaterialId       = materialId,
                WarehouseId      = warehouseId,
                PackageId        = packageId,
                ExpectedQuantity = expectedQuantity,
                AcceptedQuantity = acceptedQuantity,
                RejectedQuantity = rejectedQuantity,
                DamagedQuantity  = damagedQuantity,
                Reason           = reason,
                RecordedByUserId = recordedByUserId,
                DeviceId         = deviceId,
                CreatedAt        = createdAt,
            }, ct);

    public async Task<IReadOnlyList<ReceivingDiscrepancyDto>> GetDiscrepanciesBySourceAsync(
        string sourceType, int sourceId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<ReceivingDiscrepancyDto>(
            "dbo.usp_ReceivingDiscrepancies_GetBySource",
            new { SourceType = sourceType, SourceId = sourceId }, ct)];

    public Task<int> MarkPackageDamagedAsync(int packageId, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Packages_MarkDamaged",
            new { PackageId = packageId, Now = now }, ct);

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
