namespace MMS.MasterData.Features.Units;

/// <summary>Đơn vị tính (bảng dbo.UnitsOfMeasure).</summary>
public sealed class UnitOfMeasure
{
    public int    Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public byte   DecimalPlaces { get; set; }
    public bool   IsActive { get; set; }

    /// <summary>Số vật tư đang dùng đơn vị tính này.</summary>
    public int MaterialCount { get; set; }
}
