namespace MMS.MasterData.Features.Suppliers;

public interface ISupplierRepository
{
    // --- Suppliers ---
    Task<PagedResult<Supplier>> SearchSuppliersAsync(
        PagedQuery query, SupplierFilter? filter = null, CancellationToken cancellationToken = default);
    Task<Supplier?> GetSupplierByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Supplier?> GetSupplierByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<int> InsertSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default);
    Task<int> UpdateSupplierAsync(Supplier supplier, byte[] rowVersion, CancellationToken cancellationToken = default);
    Task<int> SetSupplierActiveAsync(int id, bool isActive, DateTime whenUtc, int? updatedBy, CancellationToken cancellationToken = default);
}
