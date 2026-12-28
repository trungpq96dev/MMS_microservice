namespace MMS.MasterData.Features.Departments;

/// <summary>Phòng ban.</summary>
public sealed record DepartmentDto(
    int Id,
    string Code,
    string Name,
    int? ManagerUserId,
    string? ManagerUserName,
    bool IsActive,
    string RowVersion);

public sealed record CreateDepartmentRequest(string Code, string Name, int? ManagerUserId);

public sealed record UpdateDepartmentRequest(string Name, int? ManagerUserId, bool IsActive, string RowVersion);
