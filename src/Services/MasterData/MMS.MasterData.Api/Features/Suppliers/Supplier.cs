namespace MMS.MasterData.Features.Suppliers;

/// <summary>Nhà cung cấp (bảng dbo.Suppliers).</summary>
public sealed class Supplier
{
    public int      Id { get; set; }
    public string   Code { get; set; } = string.Empty;
    public string   Name { get; set; } = string.Empty;
    public string?  ContactName { get; set; }
    public string?  Email { get; set; }
    public string?  Phone { get; set; }
    public string?  Address { get; set; }
    public bool     IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public int?     CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int?     UpdatedBy { get; set; }
    public byte[]?  RowVersion { get; set; }
}
