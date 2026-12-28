namespace MMS.Identity.Features.Excel;

public sealed record StgUserRow(
    int RowNumber, string? UserName, string? PasswordHash, string? FullName,
    string? Email, string? DepartmentCode, string? PhoneNumber, string? RoleCodes,
    bool IsActive, bool MustChangePassword, bool HasNewPassword, bool IsValid, string? ErrorMessage);

public sealed record StgRoleRow(
    int RowNumber, string? Code, string? Name, string? Description,
    bool IsActive, bool IsValid, string? ErrorMessage);
