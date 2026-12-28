using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MMS.Warehouse.Features.QrCodes;

/// <summary>
/// Sinh ảnh QR để in (spec 6.1).
/// Ảnh PNG theo cặp (payload, size) là bất biến nên được cache trong Redis (QĐ-39).
/// </summary>
[ApiController]
[Route("api/qr")]
[Authorize(Policy = Policies.MasterDataRead)]
public sealed class QrCodesController : ControllerBase
{
    private readonly IQrCodeGenerator _generator;
    private readonly ICacheService    _cache;
    private readonly TimeSpan         _ttl;

    public QrCodesController(
        IQrCodeGenerator generator,
        ICacheService cache,
        IOptions<RedisOptions> redisOptions)
    {
        _generator = generator;
        _cache     = cache;
        _ttl       = TimeSpan.FromSeconds(Math.Max(60, redisOptions.Value.QrTtlSeconds));
    }

    /// <summary>Ảnh PNG của mã QR cho một chuỗi mã.</summary>
    [HttpGet("{payload}")]
    [Produces("image/png")]
    public async Task<IActionResult> GetAsync(
        string payload, [FromQuery] int size = 8, CancellationToken ct = default)
    {
        var png = await _cache.GetBytesOrCreateAsync(
            CacheKeys.QrPng(payload, size),
            _ttl,
            _ => Task.FromResult(_generator.CreatePng(payload, size)),
            ct);

        Response.Headers.CacheControl = "private, max-age=86400";

        return File(png, "image/png", $"{payload}.png");
    }
}
