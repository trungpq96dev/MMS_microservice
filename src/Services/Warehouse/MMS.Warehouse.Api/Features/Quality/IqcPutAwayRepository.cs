namespace MMS.Warehouse.Features.Quality;

public interface IIqcPutAwayRepository
{
    Task<IReadOnlyList<IqcInspectionDto>> SearchIqcAsync(
        int? warehouseId, string? status, CancellationToken ct = default);

    Task<int> CreateIqcAsync(
        CreateIqcRequest req, int? createdByUserId, CancellationToken ct = default);

    Task<string> CompleteIqcAsync(
        int id, CompleteIqcRequest req, int inspectorUserId, CancellationToken ct = default);

    Task<IReadOnlyList<PutAwayTaskDto>> SearchPutAwayAsync(
        int? warehouseId, string? status, CancellationToken ct = default);

    Task<string> CompletePutAwayAsync(
        int id, CompletePutAwayRequest req, Guid scanId, int completedById, CancellationToken ct = default);
}

public sealed class IqcPutAwayRepository : IIqcPutAwayRepository
{
    private readonly IUnitOfWork _uow;

    public IqcPutAwayRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<IReadOnlyList<IqcInspectionDto>> SearchIqcAsync(
        int? warehouseId, string? status, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<IqcInspectionDto>(
            "dbo.usp_Iqc_Search",
            new { WarehouseId = warehouseId, Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim() },
            ct);
        return rows.ToList();
    }

    public Task<int> CreateIqcAsync(
        CreateIqcRequest req, int? createdByUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Iqc_Create",
            new
            {
                req.WarehouseId,
                req.MaterialId,
                req.InspectedQty,
                req.InboundRequestId,
                req.PurchaseOrderId,
                req.LotId,
                req.PackageId,
                req.Notes,
                CreatedByUserId = createdByUserId
            },
            ct);

    public Task<string> CompleteIqcAsync(
        int id, CompleteIqcRequest req, int inspectorUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<string>(
            "dbo.usp_Iqc_Complete",
            new
            {
                Id = id,
                req.PassedQty,
                req.RejectedQty,
                req.ScrapQty,
                req.DefectReason,
                req.Notes,
                InspectorUserId = inspectorUserId
            },
            ct);

    public async Task<IReadOnlyList<PutAwayTaskDto>> SearchPutAwayAsync(
        int? warehouseId, string? status, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<PutAwayTaskDto>(
            "dbo.usp_PutAway_Search",
            new { WarehouseId = warehouseId, Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim() },
            ct);
        return rows.ToList();
    }

    public Task<string> CompletePutAwayAsync(
        int id, CompletePutAwayRequest req, Guid scanId, int completedById, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<string>(
            "dbo.usp_PutAway_Complete",
            new
            {
                Id = id,
                req.ToBinId,
                req.MovedQty,
                ScanId = scanId,
                CompletedById = completedById,
                req.Notes
            },
            ct);
}
