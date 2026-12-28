namespace MMS.Identity.Features.Roles;

/// <summary>Vai trò người dùng (bảng dbo.Roles, spec 2.2).</summary>
public sealed class Role
{
    public int     Id { get; set; }
    public string  Code { get; set; } = string.Empty;
    public string  Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool    IsActive { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Số người dùng đang được gán vai trò này (tính từ UserRoles).</summary>
    public int UserCount { get; set; }
}
