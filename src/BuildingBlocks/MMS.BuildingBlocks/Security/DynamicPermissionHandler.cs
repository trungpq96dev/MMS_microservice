using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace MMS.BuildingBlocks;

/// <summary>Yêu cầu phân quyền động theo danh sách Permission.Code trong DB (chỉ cần khớp ít nhất 1 quyền).</summary>
public sealed class DynamicPermissionRequirement : IAuthorizationRequirement
{
    public IReadOnlyList<string> RequiredPermissions { get; }

    public DynamicPermissionRequirement(IEnumerable<string> requiredPermissions)
    {
        RequiredPermissions = requiredPermissions
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

/// <summary>
/// Cung cấp AuthorizationPolicy động cho cả các constant trong Policies.* lẫn Permission.Code trực tiếp
/// (ví dụ "Materials.Import", "Suppliers.Create") mà không cần hardcode danh sách Role.
/// </summary>
public sealed class DynamicPermissionPolicyProvider : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallback;

    public DynamicPermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    {
        _fallback = new DefaultAuthorizationPolicyProvider(options);
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _fallback.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (Policies.PolicyPermissions.TryGetValue(policyName, out var mappedPermissions))
        {
            var policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new DynamicPermissionRequirement(mappedPermissions))
                .Build();
            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        if (policyName.Contains('.', StringComparison.Ordinal))
        {
            var policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new DynamicPermissionRequirement([policyName]))
                .Build();
            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        return _fallback.GetPolicyAsync(policyName);
    }
}

/// <summary>Handler kiểm tra quyền động từ dbo.RolePermissions theo role claim của user.</summary>
public sealed class DynamicPermissionAuthorizationHandler : AuthorizationHandler<DynamicPermissionRequirement>
{
    private readonly IPermissionChecker _permissions;

    public DynamicPermissionAuthorizationHandler(IPermissionChecker permissions)
    {
        _permissions = permissions;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        DynamicPermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var roles = context.User.FindAll(ClaimTypes.Role)
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToList();

        if (await _permissions.HasAnyPermissionAsync(roles, requirement.RequiredPermissions))
        {
            context.Succeed(requirement);
        }
    }
}
