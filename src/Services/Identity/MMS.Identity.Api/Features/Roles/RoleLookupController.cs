using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Identity.Features.Roles;

public sealed record LookupItemDto(int Id, string Code, string Name);

/// <summary>Các lookup khác thuộc MasterData; Gateway tách riêng đường dẫn này về Identity.</summary>
[Route("api/lookups/roles")]
[Authorize(Policy = Policies.MasterDataRead)]
public sealed class RoleLookupController(IUnitOfWork uow) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LookupItemDto>>> ListAsync(CancellationToken cancellationToken) =>
        Ok((await uow.QueryAsync<LookupItemDto>(
            "SELECT Id, Code, Name FROM dbo.Roles WHERE IsActive = 1 ORDER BY Id;", null, cancellationToken)).ToList());
}
