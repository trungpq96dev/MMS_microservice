namespace MMS.Warehouse.Features.Quality;

/// <summary>Nghiệp vụ kiểm tra chất lượng đầu vào (IQC) và cất hàng (Put-away).</summary>
public sealed class IqcPutAwayService
{
    private readonly IIqcPutAwayRepository _repo;
    private readonly IUnitOfWork           _uow;
    private readonly FiscalPeriodGuard     _period;
    private readonly IAuditService         _audit;
    private readonly ICurrentUser          _currentUser;
    private readonly IDateTimeProvider     _clock;

    public IqcPutAwayService(
        IIqcPutAwayRepository repo,
        IUnitOfWork uow,
        FiscalPeriodGuard period,
        IAuditService audit,
        ICurrentUser currentUser,
        IDateTimeProvider clock)
    {
        _repo        = repo;
        _uow         = uow;
        _period      = period;
        _audit       = audit;
        _currentUser = currentUser;
        _clock       = clock;
    }

    public Task<IReadOnlyList<IqcInspectionDto>> SearchIqcAsync(
        int? warehouseId, string? status, CancellationToken ct = default) =>
        _repo.SearchIqcAsync(warehouseId, status, ct);

    public Task<int> CreateIqcAsync(CreateIqcRequest req, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var id = await _repo.CreateIqcAsync(req, _currentUser.UserId, innerCt);

            await _audit.LogAsync(
                AuditActions.Create, AuditEntityTypes.IqcInspection, id,
                newValue: req,
                description: $"Created IQC inspection for material #{req.MaterialId}, qty {req.InspectedQty}.",
                cancellationToken: innerCt);

            return id;
        }, cancellationToken: ct);

    public Task<string> CompleteIqcAsync(int id, CompleteIqcRequest req, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await _period.EnsureOpenAsync(_clock.UtcNow, innerCt);

            var status = await _repo.CompleteIqcAsync(id, req, _currentUser.UserId!.Value, innerCt);

            await _audit.LogAsync(
                AuditActions.IqcComplete, AuditEntityTypes.IqcInspection, id,
                newValue: new { req.PassedQty, req.RejectedQty, req.ScrapQty, status, req.DefectReason },
                description: $"Completed IQC inspection #{id} with status {status}.",
                cancellationToken: innerCt);

            return status;
        }, cancellationToken: ct);

    public Task<IReadOnlyList<PutAwayTaskDto>> SearchPutAwayAsync(
        int? warehouseId, string? status, CancellationToken ct = default) =>
        _repo.SearchPutAwayAsync(warehouseId, status, ct);

    public Task<string> CompletePutAwayAsync(int id, CompletePutAwayRequest req, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await _period.EnsureOpenAsync(_clock.UtcNow, innerCt);

            var scanId = req.ScanId ?? Guid.NewGuid();
            var status = await _repo.CompletePutAwayAsync(id, req, scanId, _currentUser.UserId!.Value, innerCt);

            await _audit.LogAsync(
                AuditActions.PutAwayComplete, AuditEntityTypes.PutAwayTask, id,
                newValue: new { req.ToBinId, req.MovedQty, scanId, status },
                description: $"Completed put-away task #{id} into bin #{req.ToBinId}, qty {req.MovedQty}.",
                cancellationToken: innerCt);

            return status;
        }, cancellationToken: ct);
}
