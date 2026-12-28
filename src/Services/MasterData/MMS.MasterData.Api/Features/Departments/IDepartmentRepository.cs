namespace MMS.MasterData.Features.Departments;

public interface IDepartmentRepository
{
    Task<PagedResult<Department>> SearchAsync(PagedQuery query, CancellationToken cancellationToken = default);

    Task<Department?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<Department?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);

    Task<int> InsertAsync(Department department, CancellationToken cancellationToken = default);

    Task<int> UpdateAsync(Department department, byte[] rowVersion, CancellationToken cancellationToken = default);
}
