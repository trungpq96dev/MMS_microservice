using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.BuildingBlocks;

/// <summary>
/// Import/Export Excel danh mục. Quyền đi theo từng danh mục (Materials.Import, Users.Export...),
/// không dùng một quyền chung: ai xem được vật tư không có nghĩa là tải được danh sách người dùng.
/// </summary>
[Route("api/master-excel")]
[Authorize]
public abstract class MasterExcelControllerBase(MasterExcelServiceBase excel, IAuthorizationService authorization)
    : ApiControllerBase
{
    private const string ReadPolicy  = "MasterData.Read";
    private const string WritePolicy = "MasterData.Write";

    private const long MaxUploadBytes = 10 * 1024 * 1024;

    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
        { "materials", "categories", "uoms", "suppliers", "warehouses", "departments", "users", "roles" };

    [HttpGet("{entity}/export")]
    public async Task<IActionResult> ExportAsync(string entity, CancellationToken ct)
    {
        if (!await AllowedAsync(entity, "Export", ReadPolicy))
        {
            return Forbid();
        }

        var file = await excel.ExportAsync(entity, ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    [HttpPost("{entity}/import")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<MasterImportResultDto>> ImportAsync(string entity, IFormFile? file, CancellationToken ct)
    {
        if (!await AllowedAsync(entity, "Import", WritePolicy))
        {
            return Forbid();
        }

        var problem = file switch
        {
            null or { Length: 0 }      => "Please select an Excel file (.xlsx) to import.",
            { Length: > MaxUploadBytes } => "Excel file exceeds the 10 MB limit.",
            _ when !string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase)
                => "Only .xlsx Excel file format is supported.",
            _ => null
        };

        if (problem is not null)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, problem);
        }

        await using var stream = file!.OpenReadStream();
        return Ok(await excel.ImportAsync(entity, stream, ct));
    }

    private async Task<bool> AllowedAsync(string entity, string action, string fallback)
    {
        var key    = entity.Trim().ToLowerInvariant();
        var policy = Known.Contains(key) ? $"{char.ToUpperInvariant(key[0])}{key[1..]}.{action}" : fallback;
        return (await authorization.AuthorizeAsync(User, policy)).Succeeded;
    }
}
