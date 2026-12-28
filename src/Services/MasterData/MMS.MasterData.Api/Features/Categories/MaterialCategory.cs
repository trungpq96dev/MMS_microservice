namespace MMS.MasterData.Features.Categories;

/// <summary>Nhóm vật tư (bảng dbo.MaterialCategories).</summary>
public sealed class MaterialCategory
{
    public int      Id { get; set; }
    public string   Code { get; set; } = string.Empty;
    public string   Name { get; set; } = string.Empty;
    public bool     IsActive { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Số vật tư thuộc nhóm này.</summary>
    public int MaterialCount { get; set; }
}
