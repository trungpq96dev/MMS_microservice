namespace MMS.Warehouse.Features.Stocktakes;

public interface IStocktakeRepository
{
    Task<IReadOnlyList<StocktakeSessionDto>> SearchAsync(
        int? warehouseId, string? status, CancellationToken ct = default);

    Task<StocktakeDetailDto?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<int> CreateAsync(CreateStocktakeRequest req, int createdByUserId, CancellationToken ct = default);

    Task<int> RecordCountAsync(int lineId, RecordStocktakeCountRequest req, int countedByUserId, CancellationToken ct = default);

    Task<int> SubmitAsync(int id, CancellationToken ct = default);

    Task<string> ApproveAsync(int id, int approvedByUserId, CancellationToken ct = default);

    Task<int> CancelAsync(int id, CancellationToken ct = default);
}

public sealed class StocktakeRepository : IStocktakeRepository
{
    private readonly IUnitOfWork _uow;

    public StocktakeRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<IReadOnlyList<StocktakeSessionDto>> SearchAsync(
        int? warehouseId, string? status, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<StocktakeSessionDto>(
            "dbo.usp_Stocktakes_Search",
            new { WarehouseId = warehouseId, Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim() },
            ct);
        return rows.ToList();
    }

    public async Task<StocktakeDetailDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Stocktakes_GetById", new { Id = id }, ct);
        var header = await grid.ReadFirstOrDefaultAsync<StocktakeSessionDto>();
        if (header is null) return null;
        var lines = (await grid.ReadAsync<StocktakeLineDto>()).ToList();
        return new StocktakeDetailDto(header, lines);
    }

    public Task<int> CreateAsync(
        CreateStocktakeRequest req, int createdByUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Stocktakes_Create",
            new
            {
                req.WarehouseId,
                req.ZoneCode,
                req.CountType,
                req.FreezeInventory,
                req.Notes,
                CreatedByUserId = createdByUserId
            },
            ct);

    public Task<int> RecordCountAsync(
        int lineId, RecordStocktakeCountRequest req, int countedByUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Stocktakes_RecordCount",
            new
            {
                LineId = lineId,
                req.CountedQty,
                req.AdjustmentReason,
                ScanId = req.ScanId ?? Guid.NewGuid(),
                CountedByUserId = countedByUserId
            },
            ct);

    public Task<int> SubmitAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>("dbo.usp_Stocktakes_Submit", new { Id = id }, ct);

    public Task<string> ApproveAsync(int id, int approvedByUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<string>(
            "dbo.usp_Stocktakes_Approve", new { Id = id, ApprovedByUserId = approvedByUserId }, ct);

    public Task<int> CancelAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>("dbo.usp_Stocktakes_Cancel", new { Id = id }, ct);
}
