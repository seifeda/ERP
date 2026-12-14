using ERP.Modules.Identity.Contracts;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Modules;
using Microsoft.AspNetCore.Mvc;

namespace ERP.Host.Security;

public sealed class TenantModuleMiddleware(RequestDelegate next, IEnumerable<ModuleDescriptor> modules)
{
    private readonly IReadOnlyList<ModuleDescriptor> _modules = modules
        .Where(m => !string.IsNullOrWhiteSpace(m.BasePath))
        .OrderByDescending(m => m.BasePath.Length)
        .ToList();

    public async Task InvokeAsync(
        HttpContext context,
        ITenantContext tenantContext,
        ITenantAccessContract tenantAccess)
    {
        var path = context.Request.Path.Value;
        if (!string.IsNullOrWhiteSpace(path))
        {
            foreach (var module in _modules)
            {
                var apiPrefix = $"/api/v1{module.BasePath}";
                var matchesApi = path.StartsWith(apiPrefix, StringComparison.OrdinalIgnoreCase)
                    && (path.Length == apiPrefix.Length || path[apiPrefix.Length] == '/');
                var matchesUi = path.StartsWith(module.BasePath, StringComparison.OrdinalIgnoreCase)
                    && (path.Length == module.BasePath.Length || path[module.BasePath.Length] == '/');

                if (matchesApi || matchesUi)
                {
                    if (!string.Equals(module.Name, "Identity", StringComparison.OrdinalIgnoreCase))
                    {
                        var enabled = await tenantAccess.IsModuleEnabledAsync(
                            tenantContext.TenantId,
                            module.Name,
                            context.RequestAborted);

                        if (!enabled)
                        {
                            context.Response.StatusCode = StatusCodes.Status403Forbidden;
                            context.Response.ContentType = "application/problem+json";
                            var problem = new ProblemDetails
                            {
                                Status = StatusCodes.Status403Forbidden,
                                Title = "Module not enabled",
                                Detail = $"The '{module.Name}' module is not enabled for tenant '{tenantContext.TenantCode}'.",
                                Type = "https://erp.local/errors/module.disabled"
                            };
                            await context.Response.WriteAsJsonAsync(problem, context.RequestAborted);
                            return;
                        }
                    }

                    break;
                }
            }
        }

        await next(context);
    }
}
