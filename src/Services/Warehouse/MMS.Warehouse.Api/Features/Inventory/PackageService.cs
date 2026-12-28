namespace MMS.Warehouse.Features.Inventory;

/// <summary>Tra cứu kiện hàng. Phase 4 sẽ thêm phần sinh kiện từ PO.</summary>
public sealed class PackageService
{
    private readonly IPackageRepository _packages;

    public PackageService(IPackageRepository packages) => _packages = packages;

    public async Task<PagedResult<PackageDto>> SearchAsync(
        PagedQuery query, int? materialId, int? warehouseId, string? status, CancellationToken ct = default)
    {
        var result = await _packages.SearchAsync(query, materialId, warehouseId, status, ct);

        return result.Map(ToDto);
    }

    public async Task<PackageDto> GetByNumberAsync(string packageNumber, CancellationToken ct = default)
    {
        var package = await _packages.GetByNumberAsync(packageNumber.Trim(), ct)
                      ?? throw new NotFoundException(
                          WarehouseErrors.PackageNotFound, $"No package found with number {packageNumber}.");

        return ToDto(package);
    }

    private static PackageDto ToDto(Package p) =>
        new(p.Id, p.PackageNumber, p.MaterialId,
            p.MaterialCode ?? string.Empty, p.MaterialName ?? string.Empty,
            p.WarehouseCode ?? string.Empty, p.BinCode, p.LotNumber, p.LotReceiptDate,
            p.Quantity, p.Status, PackageStatuses.Label(p.Status));
}
