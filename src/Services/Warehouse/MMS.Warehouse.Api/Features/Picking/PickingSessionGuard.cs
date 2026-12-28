using Microsoft.Extensions.Logging;

namespace MMS.Warehouse.Features.Picking;

/// <summary>Quy tắc chung về phiên: ai được thao tác, gia hạn bao lâu.</summary>
public sealed class PickingSessionGuard(
    IPickingRepository picking,
    Microsoft.Extensions.Options.IOptions<PickingOptions> options,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IPermissionChecker permissions)
{
    private readonly IPickingRepository _picking = picking;
    private readonly PickingOptions _options = options.Value;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IDateTimeProvider _clock = clock;
    private readonly IPermissionChecker _permissions = permissions;

    /// <summary>Phiên đang hiệu lực và thuộc về người gọi; thiếu một trong hai là chặn.</summary>
    internal async Task<PickingSession> RequireMySessionAsync(int requestId, CancellationToken ct)
    {
        var session = await _picking.GetActiveSessionAsync(requestId, ct)
                      ?? throw new BusinessRuleException(
                          WarehouseErrors.NoActiveClaim,
                          "This request has not been claimed yet. Scan the Request QR to start picking.");

        if (session.ClaimedByUserId != _currentUser.UserId)
        {
            throw new ForbiddenException(
                    WarehouseErrors.NotClaimOwner,
                    $"This request is currently being picked by {session.ClaimedByFullName ?? session.ClaimedByUserName}.")
                .With("claimedByFullName", session.ClaimedByFullName);
        }

        if (session.ExpiresAt <= _clock.UtcNow)
        {
            throw new ConflictException(
                    WarehouseErrors.ClaimExpired,
                    "Picking session expired due to inactivity. Scan the Request QR again to continue.")
                .With("expiresAt", session.ExpiresAt);
        }

        return session;
    }

    /// <summary>
    /// Có được cưỡng chế lấy phiên khỏi tay người khác không — theo quyền
    /// <c>Picking.ForceRelease</c> trong <c>dbo.RolePermissions</c>, không
    /// theo tên role.
    /// </summary>
    internal Task<bool> CanForceReleaseAsync(CancellationToken ct) =>
        _permissions.HasAnyPermissionAsync(
            _currentUser.Roles, [Policies.PickingForceRelease], ct);

    internal async Task TouchSessionAsync(int sessionId, DateTime now, CancellationToken ct)
    {
        var timeout = ClaimTimeout;

        await _picking.TouchSessionAsync(sessionId, now, now.Add(timeout), ct);
    }

    /// <summary>Thời gian claim tự hết hạn (OQ-06). Kẹp trong khoảng hợp lý để cấu hình sai không khóa vĩnh viễn.</summary>
    internal TimeSpan ClaimTimeout => TimeSpan.FromMinutes(Math.Clamp(_options.ClaimTimeoutMinutes, 1, 24 * 60));

    internal async Task<Dictionary<int, decimal>> GetScannedTotalsAsync(int requestId, CancellationToken ct)
    {
        var scans = await _picking.GetScansAsync(requestId, includeVoided: false, ct);

        return scans
            .GroupBy(s => s.IssueRequestDetailId)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));
    }
}
