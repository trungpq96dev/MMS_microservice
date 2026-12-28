namespace MMS.MasterData.Features.Departments;

public sealed class DepartmentRepository : IDepartmentRepository
{
    private readonly IUnitOfWork _uow;

    public DepartmentRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<Department>> SearchAsync(
        PagedQuery query, CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            Search   = query.Search,
            IsActive = query.IsActive,
            SortBy   = query.SortBy,
            SortDesc = query.SortDescending,
            Offset   = query.Offset,
            PageSize = query.PageSize
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Departments_Search", parameters, cancellationToken);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<Department>()).ToList();

        return new PagedResult<Department>(items, query.Page, query.PageSize, total);
    }

    public Task<Department?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Department>(
            "dbo.usp_Departments_GetById", new { Id = id }, cancellationToken);

    public Task<Department?> GetByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Department>(
            "dbo.usp_Departments_GetByCode", new { Code = code }, cancellationToken);

    public Task<int> InsertAsync(Department department, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Departments_Insert",
            new
            {
                department.Code,
                department.Name,
                department.ManagerUserId,
                department.IsActive,
                department.CreatedAt,
                department.CreatedBy
            },
            cancellationToken);

    public Task<int> UpdateAsync(Department department, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Departments_Update",
            new
            {
                department.Id,
                department.Name,
                department.ManagerUserId,
                department.IsActive,
                department.UpdatedAt,
                department.UpdatedBy,
                RowVersion = rowVersion
            },
            cancellationToken);
}
