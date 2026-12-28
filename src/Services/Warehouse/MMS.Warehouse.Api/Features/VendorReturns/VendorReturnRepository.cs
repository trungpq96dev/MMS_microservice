namespace MMS.Warehouse.Features.VendorReturns;

public interface IVendorReturnRepository
{
    Task<IReadOnlyList<VendorReturnListItemDto>> SearchAsync(
        int? warehouseId, int? supplierId, string? status, CancellationToken ct = default);

    Task<VendorReturnDetailDto?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<int> CreateAsync(CreateVendorReturnInput input, int createdByUserId, CancellationToken ct = default);

    Task<int> ApproveAsync(int id, int approvedByUserId, CancellationToken ct = default);

    Task<string> DispatchAsync(int id, int dispatchedByUserId, CancellationToken ct = default);

    Task<int> CompleteAsync(int id, CancellationToken ct = default);

    Task<int> CancelAsync(int id, CancellationToken ct = default);
}

public sealed class VendorReturnRepository : IVendorReturnRepository
{
    private readonly IUnitOfWork _uow;

    public VendorReturnRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<IReadOnlyList<VendorReturnListItemDto>> SearchAsync(
        int? warehouseId, int? supplierId, string? status, CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<VendorReturnListItemDto>(
            "dbo.usp_VendorReturns_Search",
            new
            {
                WarehouseId = warehouseId,
                SupplierId = supplierId,
                Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim()
            },
            ct);
        return rows.ToList();
    }

    public async Task<VendorReturnDetailDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_VendorReturns_GetById", new { Id = id }, ct);
        var header = await grid.ReadFirstOrDefaultAsync<VendorReturnListItemDto>();
        if (header is null) return null;
        var lines = (await grid.ReadAsync<VendorReturnLineDto>()).ToList();
        return new VendorReturnDetailDto(header, lines);
    }

    public Task<int> CreateAsync(
        CreateVendorReturnInput input, int createdByUserId, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var id = await _uow.ExecuteScalarSpAsync<int>(
                "dbo.usp_VendorReturns_Create",
                new
                {
                    input.SupplierId,
                    input.WarehouseId,
                    Reason = input.Reason.Trim(),
                    input.SourceInboundRequestId,
                    input.SourceIqcId,
                    input.Notes,
                    CreatedByUserId = createdByUserId
                },
                innerCt);

            if (input.Lines is { Count: > 0 })
            {
                var lineNo = 1;
                foreach (var line in input.Lines)
                {
                    await _uow.ExecuteScalarSpAsync<int>(
                        "dbo.usp_VendorReturns_InsertLine",
                        new
                        {
                            VendorReturnId = id,
                            LineNumber = lineNo++,
                            line.MaterialId,
                            line.LotId,
                            line.PackageId,
                            line.FromBinId,
                            line.ReturnQuantity,
                            line.UnitCost,
                            line.Reason
                        },
                        innerCt);
                }
            }

            return id;
        }, cancellationToken: ct);

    public Task<int> ApproveAsync(int id, int approvedByUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_VendorReturns_Approve",
            new { Id = id, ApprovedByUserId = approvedByUserId }, ct);

    public Task<string> DispatchAsync(int id, int dispatchedByUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<string>(
            "dbo.usp_VendorReturns_Dispatch",
            new { Id = id, DispatchedByUserId = dispatchedByUserId }, ct);

    public Task<int> CompleteAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_VendorReturns_Complete", new { Id = id }, ct);

    public Task<int> CancelAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_VendorReturns_Cancel", new { Id = id }, ct);
}
