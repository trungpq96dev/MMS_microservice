namespace MMS.Warehouse.Features.Inventory;

/// <summary>Cảnh báo hết hạn (FEFO), tồn lâu ngày (Aging) và tách kiện lẻ (Split Package).</summary>
public sealed class InventoryAlertsService
{
    private readonly IInventoryAlertsRepository _repo;
    private readonly IUnitOfWork                _uow;
    private readonly FiscalPeriodGuard          _period;
    private readonly IAuditService              _audit;
    private readonly IDateTimeProvider          _clock;

    public InventoryAlertsService(
        IInventoryAlertsRepository repo,
        IUnitOfWork uow,
        FiscalPeriodGuard period,
        IAuditService audit,
        IDateTimeProvider clock)
    {
        _repo   = repo;
        _uow    = uow;
        _period = period;
        _audit  = audit;
        _clock  = clock;
    }

    public Task<IReadOnlyList<ExpiryAlertDto>> GetExpiryAlertsAsync(
        int? warehouseId, int daysAhead, CancellationToken ct = default) =>
        _repo.GetExpiryAlertsAsync(warehouseId, daysAhead, ct);

    public Task<IReadOnlyList<AgingStockDto>> GetAgingReportAsync(
        int? warehouseId, CancellationToken ct = default) =>
        _repo.GetAgingReportAsync(warehouseId, ct);

    public Task<SplitPackageResultDto> SplitPackageAsync(
        int packageId, SplitPackageRequest req, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await _period.EnsureOpenAsync(_clock.UtcNow, innerCt);

            var result = await _repo.SplitPackageAsync(packageId, req.SplitQty, req.NewBinId, innerCt);

            await _audit.LogAsync(
                AuditActions.PackageSplit, AuditEntityTypes.Package, packageId,
                newValue: result,
                description: $"Split package #{packageId} into child {result.ChildPackageNumber} ({result.ChildQuantity}).",
                cancellationToken: innerCt);

            return result;
        }, cancellationToken: ct);
}
