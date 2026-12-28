namespace MMS.MasterData.Features.Categories;

/// <summary>Nhóm vật tư (Master Category).</summary>
public sealed record MaterialCategoryDto(
    int Id,
    string Code,
    string Name,
    bool IsActive,
    DateTime CreatedAt,
    int MaterialCount);

public sealed record CreateMaterialCategoryRequest(
    string Code,
    string Name);

public sealed record UpdateMaterialCategoryRequest(
    string Name,
    bool IsActive);
