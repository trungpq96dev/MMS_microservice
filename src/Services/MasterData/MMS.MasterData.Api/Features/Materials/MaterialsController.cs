using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.MasterData.Features.Materials;

/// <summary>Danh mục vật tư (spec 3, 18 - Master Data).</summary>
[Route("api/materials")]
public sealed class MaterialsController : ApiControllerBase
{
    private readonly MaterialService        _materials;
    private readonly MaterialRoutingService _routing;
    private readonly IMaterialRepository    _repo;

    public MaterialsController(MaterialService materials, MaterialRoutingService routing, IMaterialRepository repo)
    {
        _materials = materials;
        _routing   = routing;
        _repo      = repo;
    }

    /// <summary>Danh sách vật tư, có phân trang, lọc và sắp xếp.</summary>
    [HttpGet]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(PagedResult<MaterialListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<MaterialListItemDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] int? categoryId,
        [FromQuery] int? warehouseId,
        [FromQuery] int? supplierId,
        [FromQuery] bool? allowSizeRounding,
        [FromQuery] string? materialRoutingType,
        [FromQuery] string? materialCode,
        [FromQuery] string? materialName,
        [FromQuery] bool? onlyValid,
        CancellationToken cancellationToken) =>
        Ok(await _materials.SearchAsync(
            query, categoryId, warehouseId, supplierId, allowSizeRounding, materialRoutingType,
            materialCode, materialName, onlyValid, cancellationToken));

    /// <summary>Quy tắc phân luồng của một vật tư (Normal / Paint / Special).</summary>
    [HttpGet("{id:int}/routing")]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(MaterialRoutingDecision), StatusCodes.Status200OK)]
    public async Task<ActionResult<MaterialRoutingDecision>> GetRoutingAsync(
        int id, CancellationToken cancellationToken)
    {
        var material = await _repo.GetByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.Material, id);
        return Ok(_routing.Resolve(material));
    }

    /// <summary>Chi tiết một vật tư.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(MaterialDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MaterialDetailDto>> GetAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _materials.GetByIdAsync(id, cancellationToken));

    /// <summary>Tạo vật tư mới.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.MaterialsCreate)]
    [ProducesResponseType(typeof(MaterialDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<MaterialDetailDto>> CreateAsync(
        [FromBody] CreateMaterialRequest request, CancellationToken cancellationToken)
    {
        var created = await _materials.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    /// <summary>Cập nhật vật tư; cần rowVersion lấy từ lần đọc gần nhất.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.MaterialsUpdate)]
    [ProducesResponseType(typeof(MaterialDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<MaterialDetailDto>> UpdateAsync(
        int id, [FromBody] UpdateMaterialRequest request, CancellationToken cancellationToken) =>
        Ok(await _materials.UpdateAsync(id, request, cancellationToken));

    /// <summary>Kích hoạt lại vật tư.</summary>
    [HttpPost("{id:int}/activate")]
    [Authorize(Policy = Policies.MaterialsUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ActivateAsync(int id, CancellationToken cancellationToken)
    {
        await _materials.SetActiveAsync(id, true, cancellationToken);
        return NoContent();
    }

    /// <summary>Ngừng sử dụng vật tư (không xóa cứng, giữ nguyên lịch sử giao dịch).</summary>
    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = Policies.MaterialsUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeactivateAsync(int id, CancellationToken cancellationToken)
    {
        await _materials.SetActiveAsync(id, false, cancellationToken);
        return NoContent();
    }

    /// <summary>Danh sách quy đổi đơn vị tính (UoM Conversions) của vật tư.</summary>
    [HttpGet("{id:int}/uom-conversions")]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(IReadOnlyList<MaterialUomConversionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MaterialUomConversionDto>>> GetUomConversionsAsync(
        int id, CancellationToken cancellationToken)
    {
        _ = await _repo.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.Material, id);
        return Ok(await _repo.GetUomConversionsAsync(id, cancellationToken));
    }

    /// <summary>Thêm hoặc cập nhật quy đổi đơn vị tính (vd: 1 Thùng = 120 Cái).</summary>
    [HttpPost("{id:int}/uom-conversions")]
    [Authorize(Policy = Policies.MaterialsUpdate)]
    [ProducesResponseType(typeof(IReadOnlyList<MaterialUomConversionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MaterialUomConversionDto>>> UpsertUomConversionAsync(
        int id,
        [FromBody] UpsertMaterialUomConversionRequest request,
        [FromServices] ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        _ = await _repo.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.Material, id);

        if (request.FromUomId == request.ToUomId || request.ConversionFactor <= 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                "From/To units must differ and conversion factor must be greater than 0.");
        }

        await _repo.UpsertUomConversionAsync(
            id, request.FromUomId, request.ToUomId, request.ConversionFactor,
            request.IsDefaultPurchaseUom, currentUser.UserId, cancellationToken);

        return Ok(await _repo.GetUomConversionsAsync(id, cancellationToken));
    }

    /// <summary>Xóa một dòng quy đổi đơn vị tính.</summary>
    [HttpDelete("{id:int}/uom-conversions/{conversionId:int}")]
    [Authorize(Policy = Policies.MaterialsUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteUomConversionAsync(
        int id, int conversionId, CancellationToken cancellationToken)
    {
        await _repo.DeleteUomConversionAsync(conversionId, id, cancellationToken);
        return NoContent();
    }
}
