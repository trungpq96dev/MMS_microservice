namespace MMS.MasterData.Features.Departments;

/// <summary>Phòng ban (bảng dbo.Departments).</summary>
public sealed class Department
{
    public int      Id { get; set; }
    public string   Code { get; set; } = string.Empty;
    public string   Name { get; set; } = string.Empty;
    public int?     ManagerUserId { get; set; }
    public bool     IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public int?     CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int?     UpdatedBy { get; set; }
    public byte[]?  RowVersion { get; set; }

    public string? ManagerUserName { get; set; }
}
