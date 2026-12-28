namespace MMS.MasterData.Features.Warehouses;

/// <summary>Kho (bảng dbo.Warehouses, spec 2.1).</summary>
public sealed class Warehouse
{
    public int      Id { get; set; }
    public string   Code { get; set; } = string.Empty;
    public string   Name { get; set; } = string.Empty;
    public string   WarehouseType { get; set; } = WarehouseTypes.Other;
    public string?  Description { get; set; }
    public bool     IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public int?     CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int?     UpdatedBy { get; set; }
    public byte[]?  RowVersion { get; set; }
}
