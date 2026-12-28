namespace MMS.Warehouse.Features.Stocktakes;

/// <summary>Nghiệp vụ kiểm kê định kỳ (Cycle Count / Stocktake) và điều chỉnh tồn kho.</summary>
public sealed class StocktakeService
{
    private readonly IStocktakeRepository _repo;
    private readonly IUnitOfWork          _uow;
    private readonly FiscalPeriodGuard    _period;
    private readonly IAuditService        _audit;
    private readonly ICurrentUser         _currentUser;
    private readonly IDateTimeProvider    _clock;

    public StocktakeService(
        IStocktakeRepository repo,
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

    public Task<IReadOnlyList<StocktakeSessionDto>> SearchAsync(
        int? warehouseId, string? status, CancellationToken ct = default) =>
        _repo.SearchAsync(warehouseId, status, ct);

    public async Task<StocktakeDetailDto> GetByIdAsync(int id, CancellationToken ct = default) =>
        await _repo.GetByIdAsync(id, ct)
        ?? throw new NotFoundException("Stocktake session not found.");

    public Task<StocktakeDetailDto> CreateAsync(CreateStocktakeRequest req, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var id = await _repo.CreateAsync(req, _currentUser.UserId!.Value, innerCt);

            await _audit.LogAsync(
                AuditActions.Create, AuditEntityTypes.StocktakeSession, id,
                newValue: new { req.WarehouseId, req.ZoneCode, req.CountType, req.FreezeInventory },
                description: $"Created stocktake session #{id} for warehouse #{req.WarehouseId}.",
                cancellationToken: innerCt);

            return (await _repo.GetByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    public Task<bool> RecordCountAsync(int lineId, RecordStocktakeCountRequest req, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var affected = await _repo.RecordCountAsync(lineId, req, _currentUser.UserId!.Value, innerCt);

            if (affected > 0)
            {
                await _audit.LogAsync(
                    AuditActions.StocktakeCount, AuditEntityTypes.StocktakeSession, lineId,
                    newValue: new { lineId, req.CountedQty, req.AdjustmentReason },
                    description: $"Recorded stocktake count {req.CountedQty} for line #{lineId}.",
                    cancellationToken: innerCt);
            }

            return affected > 0;
        }, cancellationToken: ct);

    public Task SubmitAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await EnsureChangedAsync(id, await _repo.SubmitAsync(id, innerCt), "submitted", innerCt);

            await _audit.LogAsync(
                AuditActions.Submit, AuditEntityTypes.StocktakeSession, id,
                newValue: new { status = "PendingApproval" },
                description: $"Submitted stocktake session #{id} for approval.",
                cancellationToken: innerCt);

            return true;
        }, cancellationToken: ct);

    public Task<string> ApproveAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await _period.EnsureOpenAsync(_clock.UtcNow, innerCt);

            var status = await _repo.ApproveAsync(id, _currentUser.UserId!.Value, innerCt);

            await _audit.LogAsync(
                AuditActions.StocktakeApprove, AuditEntityTypes.StocktakeSession, id,
                newValue: new { status },
                description: $"Approved stocktake session #{id} and applied inventory adjustments.",
                cancellationToken: innerCt);

            return status;
        }, cancellationToken: ct);

    public Task CancelAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await EnsureChangedAsync(id, await _repo.CancelAsync(id, innerCt), "cancelled", innerCt);

            await _audit.LogAsync(
                AuditActions.Cancel, AuditEntityTypes.StocktakeSession, id,
                newValue: new { status = "Cancelled" },
                description: $"Cancelled stocktake session #{id}.",
                cancellationToken: innerCt);

            return true;
        }, cancellationToken: ct);

    /// <summary>Không đổi được dòng nào: phiếu không có, hoặc đang ở trạng thái không cho phép.</summary>
    private async Task EnsureChangedAsync(int id, int affected, string action, CancellationToken ct)
    {
        if (affected == 0)
        {
            var current = await GetByIdAsync(id, ct);
            throw new ConflictException(
                ErrorCodes.InvalidStatusTransition,
                $"Stocktake session {current.Header.SessionNumber} is {current.Header.Status} and cannot be {action}.");
        }
    }
}
