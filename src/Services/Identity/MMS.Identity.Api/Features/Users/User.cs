namespace MMS.Identity.Features.Users;

/// <summary>Tài khoản người dùng (bảng dbo.Users).</summary>
public sealed class User
{
    public int      Id { get; set; }
    public string   UserName { get; set; } = string.Empty;
    public string   PasswordHash { get; set; } = string.Empty;
    public string   FullName { get; set; } = string.Empty;
    public string   Email { get; set; } = string.Empty;
    public int?     DepartmentId { get; set; }
    public string?  PhoneNumber { get; set; }
    public string?  JobTitle { get; set; }
    public bool     IsActive { get; set; }
    public bool     MustChangePassword { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public int?     CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int?     UpdatedBy { get; set; }
    public byte[]?  RowVersion { get; set; }

    /// <summary>Nạp riêng từ UserRoles; không phải cột của bảng Users.</summary>
    public List<string> Roles { get; set; } = [];

    /// <summary>Tên phòng ban, nạp kèm khi join.</summary>
    public string? DepartmentName { get; set; }
}
