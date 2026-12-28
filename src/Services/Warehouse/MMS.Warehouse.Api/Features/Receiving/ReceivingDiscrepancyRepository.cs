namespace MMS.Warehouse.Features.Receiving;

public sealed class ReceivingDiscrepancyRepository(
    IUnitOfWork uow)
    : IReceivingDiscrepancyRepository
{
    private readonly IUnitOfWork _uow = uow;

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
}
