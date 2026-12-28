namespace MMS.MasterData.Features.Materials;

/// <summary>
/// Vật tư (bảng dbo.Materials, spec 3.1).
/// Các cờ BudgetRequired / PackingRequired / FIFORequired điều khiển nghiệp vụ
/// ngân sách, chia kiện và FIFO ở những phase sau (spec 3.2, OQ-04).
/// </summary>
public sealed class Material
{
    public int      Id { get; set; }
    public string   MaterialCode { get; set; } = string.Empty;
    public string   MaterialName { get; set; } = string.Empty;
    public string?  Description { get; set; }
    public int      CategoryId { get; set; }
    public int      UomId { get; set; }
    public int?     SupplierId { get; set; }
    public int?     DefaultWarehouseId { get; set; }
    public int?     DestinationWarehouseId { get; set; }
    public int?     DefaultBinId { get; set; }
    public DateOnly? ExpiryDate { get; set; }

    /// <summary>Phân luồng vật tư: Normal | Paint | Special (v2 Mục 3.5).</summary>
    public string   MaterialRoutingType { get; set; } = MaterialRoutingTypes.Normal;

    /// <summary>spec 3.2: false thì bỏ qua kiểm tra ngân sách, không tạo deduction/refund giả.</summary>
    public bool     BudgetRequired { get; set; }

    /// <summary>spec 3.2: true thì phải chia kiện theo <see cref="MasterMaterialSize"/>.</summary>
    public bool     PackingRequired { get; set; }

    public decimal  MasterMaterialSize { get; set; }

    /// <summary>
    /// Cờ làm tròn size khi đặt/nhập hàng với nhà cung cấp:
    /// true = bắt buộc đặt/nhập tròn bội số MasterMaterialSize; false = cho phép nhập lẻ.
    /// </summary>
    public bool     AllowSizeRounding { get; set; }

    /// <summary>OQ-04: true thì ép xuất lot cũ nhất, false thì chỉ gợi ý.</summary>
    public bool     FIFORequired { get; set; }

    /// <summary>OQ-11: giá chuẩn, được snapshot vào Issue Request lúc tạo.</summary>
    public decimal  StandardPrice { get; set; }

    public decimal? MinStockLevel { get; set; }
    public bool     IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public int?     CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int?     UpdatedBy { get; set; }
    public byte[]?  RowVersion { get; set; }

    // --- Nạp kèm khi join, không phải cột của bảng Materials ---
    public string? CategoryCode { get; set; }
    public string? CategoryName { get; set; }
    public string? UomCode { get; set; }
    public string? UomName { get; set; }
    public string? SupplierCode { get; set; }
    public string? SupplierName { get; set; }
    public string? DefaultWarehouseCode { get; set; }
    public string? DefaultWarehouseName { get; set; }
    public string? DestinationWarehouseCode { get; set; }
    public string? DestinationWarehouseName { get; set; }
    public string? DefaultBinCode { get; set; }
    public string? DefaultBinName { get; set; }
}
