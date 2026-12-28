namespace MMS.Warehouse.Features.VendorReturns;

/// <summary>Nghiệp vụ trả hàng lỗi về Nhà cung cấp (Return to Vendor - RTV).</summary>
public sealed class VendorReturnService
{
    private readonly IVendorReturnRepository _repo;
    private readonly IUnitOfWork             _uow;
    private readonly FiscalPeriodGuard       _period;
    private readonly IAuditService           _audit;
    private readonly ICurrentUser            _currentUser;
    private readonly IDateTimeProvider       _clock;
    private readonly VendorReturnPosting     _posting;

    public VendorReturnService(
        IVendorReturnRepository repo,
        IUnitOfWork uow,
        FiscalPeriodGuard period,
        IAuditService audit,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        VendorReturnPosting posting)
    {
        _repo        = repo;
        _uow         = uow;
        _period      = period;
        _audit       = audit;
        _currentUser = currentUser;
        _clock       = clock;
        _posting     = posting;
    }

    public Task<IReadOnlyList<VendorReturnListItemDto>> SearchAsync(
        int? warehouseId, int? supplierId, string? status, CancellationToken ct = default) =>
        _repo.SearchAsync(warehouseId, supplierId, status, ct);

    public async Task<VendorReturnDetailDto> GetByIdAsync(int id, CancellationToken ct = default) =>
        await _repo.GetByIdAsync(id, ct)
        ?? throw new NotFoundException("Vendor return not found.");

    public Task<VendorReturnDetailDto> CreateAsync(CreateVendorReturnInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var id = await _repo.CreateAsync(input, _currentUser.UserId!.Value, innerCt);

            await _audit.LogAsync(
                AuditActions.Create, AuditEntityTypes.VendorReturn, id,
                newValue: new { input.SupplierId, input.WarehouseId, input.Reason, lineCount = input.Lines?.Count ?? 0 },
                description: $"Created vendor return (RTV) #{id}.",
                cancellationToken: innerCt);

            return (await _repo.GetByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    public Task ApproveAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await EnsureChangedAsync(id, await _repo.ApproveAsync(id, _currentUser.UserId!.Value, innerCt), "approved", innerCt);

            await _audit.LogAsync(
                AuditActions.Approve, AuditEntityTypes.VendorReturn, id,
                newValue: new { status = "Approved" },
                description: $"Approved vendor return (RTV) #{id}.",
                cancellationToken: innerCt);

            return true;
        }, cancellationToken: ct);

    public Task<string> DispatchAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await _period.EnsureOpenAsync(_clock.UtcNow, innerCt);

            var status = await _repo.DispatchAsync(id, _currentUser.UserId!.Value, innerCt);
            await _posting.PostAsync((await _repo.GetByIdAsync(id, innerCt))!, innerCt);

            await _audit.LogAsync(
                AuditActions.VendorReturnDispatch, AuditEntityTypes.VendorReturn, id,
                newValue: new { status },
                description: $"Dispatched vendor return (RTV) #{id}.",
                cancellationToken: innerCt);

            return status;
        }, cancellationToken: ct);

    public Task CompleteAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await EnsureChangedAsync(id, await _repo.CompleteAsync(id, innerCt), "completed", innerCt);

            await _audit.LogAsync(
                AuditActions.VendorReturnComplete, AuditEntityTypes.VendorReturn, id,
                newValue: new { status = "Completed" },
                description: $"Completed vendor return (RTV) #{id}.",
                cancellationToken: innerCt);

            return true;
        }, cancellationToken: ct);

    public Task CancelAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await EnsureChangedAsync(id, await _repo.CancelAsync(id, innerCt), "cancelled", innerCt);

            await _audit.LogAsync(
                AuditActions.Cancel, AuditEntityTypes.VendorReturn, id,
                newValue: new { status = "Cancelled" },
                description: $"Cancelled vendor return (RTV) #{id}.",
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
                $"Vendor return {current.Header.ReturnNumber} is {current.Header.Status} and cannot be {action}.");
        }
    }
}
