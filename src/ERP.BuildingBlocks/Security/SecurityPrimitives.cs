using System.Security.Claims;
using System.Text.Encodings.Web;
using ERP.SharedKernel.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ERP.BuildingBlocks.Security;

public static class ErpClaimTypes
{
    public const string TenantId = "tenant_id";
    public const string TenantCode = "tenant_code";
    public const string Permission = "permission";
}

public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User.HasClaim(ErpClaimTypes.Permission, requirement.Permission)
            || context.User.HasClaim(ErpClaimTypes.Permission, "*"))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public const string PolicyPrefix = "perm:";

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        var existing = await base.GetPolicyAsync(policyName);
        if (existing is not null)
        {
            return existing;
        }

        if (policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal))
        {
            var permission = policyName[PolicyPrefix.Length..];
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(permission))
                .Build();
        }

        return null;
    }
}

public sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext
{
    public static readonly Guid DefaultDevTenantId = Guid.Parse("01900000-0000-7000-8000-000000000001");

    public Guid TenantId
    {
        get
        {
            var claim = httpContextAccessor.HttpContext?.User.FindFirstValue(ErpClaimTypes.TenantId);
            return Guid.TryParse(claim, out var id) ? id : DefaultDevTenantId;
        }
    }

    public string TenantCode =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(ErpClaimTypes.TenantCode) ?? "default";

    public bool HasTenant => TenantId != Guid.Empty;
}

public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public string UserId =>
        User?.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User?.FindFirstValue("sub")
        ?? "system";

    public string DisplayName =>
        User?.FindFirstValue("name")
        ?? User?.Identity?.Name
        ?? "System";

    public string Email =>
        User?.FindFirstValue(ClaimTypes.Email)
        ?? User?.FindFirstValue("email")
        ?? string.Empty;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated ?? false;

    public IReadOnlySet<string> Permissions =>
        User?.FindAll(ErpClaimTypes.Permission)
            .Select(c => c.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase)
        ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public bool HasPermission(string permission) =>
        Permissions.Contains("*") || Permissions.Contains(permission);
}

public sealed class DevelopmentAuthOptions : AuthenticationSchemeOptions
{
    public const string SchemeName = "Development";
    public Guid DefaultTenantId { get; set; } = HttpTenantContext.DefaultDevTenantId;
    public string DefaultTenantCode { get; set; } = "acme-dev";
    public string DefaultUserId { get; set; } = "dev-admin";
    public string DefaultUserName { get; set; } = "Seife (Dev Admin)";
    public string DefaultEmail { get; set; } = "admin@erp.local";
}

public sealed class DevelopmentAuthHandler(
    IOptionsMonitor<DevelopmentAuthOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<DevelopmentAuthOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var opts = Options;
        var tenantIdRaw = Request.Headers.TryGetValue("X-Dev-Tenant", out var th) && !string.IsNullOrWhiteSpace(th)
            ? th.ToString()
            : Request.Cookies["erp_dev_tenant"];
        var tenantId = Guid.TryParse(tenantIdRaw, out var parsed)
            ? parsed
            : opts.DefaultTenantId;

        var tenantCode = Request.Headers.TryGetValue("X-Dev-Tenant-Code", out var tch) && !string.IsNullOrWhiteSpace(tch)
            ? tch.ToString()
            : (!string.IsNullOrWhiteSpace(Request.Cookies["erp_dev_tenant_code"]) ? Request.Cookies["erp_dev_tenant_code"]! : opts.DefaultTenantCode);

        var userId = Request.Headers.TryGetValue("X-Dev-User", out var uh) && !string.IsNullOrWhiteSpace(uh)
            ? uh.ToString()
            : (!string.IsNullOrWhiteSpace(Request.Cookies["erp_dev_user"]) ? Request.Cookies["erp_dev_user"]! : opts.DefaultUserId);

        var displayName = Request.Headers.TryGetValue("X-Dev-User-Name", out var unh) && !string.IsNullOrWhiteSpace(unh)
            ? unh.ToString()
            : (!string.IsNullOrWhiteSpace(Request.Cookies["erp_dev_name"]) ? Request.Cookies["erp_dev_name"]! : opts.DefaultUserName);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new("sub", userId),
            new("name", displayName),
            new(ClaimTypes.Name, displayName),
            new(ClaimTypes.Email, opts.DefaultEmail),
            new(ErpClaimTypes.TenantId, tenantId.ToString()),
            new(ErpClaimTypes.TenantCode, tenantCode)
        };

        var permsRaw = Request.Headers.TryGetValue("X-Dev-Permissions", out var ph) && !string.IsNullOrWhiteSpace(ph)
            ? ph.ToString()
            : Request.Cookies["erp_dev_permissions"];

        if (!string.IsNullOrWhiteSpace(permsRaw))
        {
            foreach (var p in permsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                claims.Add(new Claim(ErpClaimTypes.Permission, p));
            }
        }
        else
        {
            claims.Add(new Claim(ErpClaimTypes.Permission, "*"));
        }

        var identity = new ClaimsIdentity(claims, DevelopmentAuthOptions.SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, DevelopmentAuthOptions.SchemeName);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
