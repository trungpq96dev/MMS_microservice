using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.BuildingBlocks;

/// <summary>
/// Gốc chung cho mọi controller: mặc định bắt buộc đăng nhập.
/// Endpoint nào mở công khai phải khai báo [AllowAnonymous] tường minh.
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public abstract class ApiControllerBase : ControllerBase;
