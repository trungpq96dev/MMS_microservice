namespace MMS.MasterData.Features.Warehouses;

/// <summary>Vị trí lưu trữ trong kho (bảng dbo.WarehouseBins, spec 2.1).</summary>
public sealed class WarehouseBin
{
    public int      Id { get; set; }
    public int      WarehouseId { get; set; }
    public string   Code { get; set; } = string.Empty;
    public string?  Name { get; set; }
    public string?  ZoneCode { get; set; }
    public string?  RackCode { get; set; }
    public string?  ShelfLevel { get; set; }
    public string   BinPurpose { get; set; } = "Storage";
    public bool     IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public int?     CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int?     UpdatedBy { get; set; }
    public byte[]?  RowVersion { get; set; }

    public string? WarehouseCode { get; set; }
    public string? WarehouseName { get; set; }
}
