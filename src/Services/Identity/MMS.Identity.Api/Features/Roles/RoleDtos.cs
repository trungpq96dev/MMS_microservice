namespace MMS.Identity.Features.Roles;

/// <summary>Một quyền chi tiết (Menu / View / Create / Update / Delete / Import / Export / Approve / Operate).</summary>
public sealed record PermissionItemDto(
    int Id,
    string Code,
    string ModuleGroup,
    string MenuKey,
    string MenuLabel,
    string ActionType,
    string Name,
    string? Description,
    int SortOrder);

/// <summary>Vai trò cho màn hình System -> Roles &amp; Permissions.</summary>
public sealed record RoleMasterDto(
    int Id,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    DateTime CreatedAt,
    int UserCount,
    IReadOnlyList<string> Policies);

public sealed record CreateRoleRequest(
    string Code,
    string Name,
    string? Description,
    bool IsActive = true,
    IReadOnlyList<string>? PermissionCodes = null);

public sealed record UpdateRoleRequest(
    string Name,
    string? Description,
    bool IsActive,
    IReadOnlyList<string>? PermissionCodes = null);
