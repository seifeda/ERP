using System.Threading.RateLimiting;
using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.BuildingBlocks.Security;
using ERP.Host.Components;
using ERP.Host.Security;
using ERP.Modules.Finance.Infrastructure;
using ERP.Modules.Finance.Infrastructure.Persistence;
using ERP.Modules.Finance.UI.Pages;
using ERP.Modules.Identity.Infrastructure;
using ERP.Modules.Identity.Infrastructure.Persistence;
using ERP.Modules.Identity.UI.Pages;
using ERP.Modules.Inventory.Infrastructure;
using ERP.Modules.Inventory.Infrastructure.Persistence;
using ERP.Modules.Inventory.UI.Pages;
using ERP.Modules.Procurement.Infrastructure;
using ERP.Modules.Procurement.Infrastructure.Persistence;
using ERP.Modules.Procurement.UI.Pages;
using ERP.Modules.Sales.Infrastructure;
using ERP.Modules.Sales.Infrastructure.Persistence;
using ERP.Modules.Sales.UI.Pages;
using ERP.Modules.Manufacturing.Infrastructure;
using ERP.Modules.Manufacturing.Infrastructure.Persistence;
using ERP.Modules.Manufacturing.UI.Pages;
using ERP.Modules.Quality.Infrastructure;
using ERP.Modules.Quality.Infrastructure.Persistence;
using ERP.Modules.Quality.UI.Pages;
using ERP.Modules.SupplyChain.Infrastructure;
using ERP.Modules.SupplyChain.Infrastructure.Persistence;
using ERP.Modules.SupplyChain.UI.Pages;
using ERP.Modules.HR.Infrastructure;
using ERP.Modules.HR.Infrastructure.Persistence;
using ERP.Modules.HR.UI.Pages;
using ERP.Modules.Projects.Infrastructure;
using ERP.Modules.Projects.UI.Pages;
using ERP.Modules.Support.Infrastructure;
using ERP.Modules.Support.UI.Pages;
using ERP.Modules.Assets.Infrastructure;
using ERP.Modules.Assets.UI.Pages;
using ERP.Modules.Compliance.Infrastructure;
using ERP.Modules.Compliance.UI.Pages;
using ERP.Modules.Analytics.Infrastructure;
using ERP.Modules.Analytics.UI.Pages;
using ERP.Modules.Platform.Infrastructure;
using ERP.Modules.Platform.UI.Pages;
using ERP.Modules.Integrations.Infrastructure;
using ERP.UI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Formatting.Compact;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Logging (Serilog structured JSON)
builder.Host.UseSerilog((ctx, cfg) =>
{
    cfg.ReadFrom.Configuration(ctx.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithMachineName()
        .WriteTo.Console(new CompactJsonFormatter());
});

// OpenTelemetry
var otelEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("ERP.Host"))
    .WithTracing(t =>
    {
        t.AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddNpgsql()
            .AddSource("ERP.Dispatcher");

        if (!string.IsNullOrWhiteSpace(otelEndpoint))
        {
            t.AddOtlpExporter(o => o.Endpoint = new Uri(otelEndpoint));
        }
    })
    .WithMetrics(m =>
    {
        m.AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation();

        if (!string.IsNullOrWhiteSpace(otelEndpoint))
        {
            m.AddOtlpExporter(o => o.Endpoint = new Uri(otelEndpoint));
        }
    });

// BuildingBlocks & Modules
builder.Services.AddBuildingBlocks(builder.Configuration);

IModule[] modules =
[
    new FinanceModule(),
    new InventoryModule(),
    new ProcurementModule(),
    new SalesModule(),
    new ManufacturingModule(),
    new QualityModule(),
    new SupplyChainModule(),
    new HrModule(),
    new ProjectsModule(),
    new SupportModule(),
    new AssetsModule(),
    new ComplianceModule(),
    new AnalyticsModule(),
    new PlatformModule(),
    new IntegrationsModule(),
    new IdentityModule()
];

foreach (var module in modules)
{
    builder.Services.AddSingleton(module.Descriptor);
    module.ConfigureServices(builder.Services, builder.Configuration);
}

// Authentication & Authorization
var authMode = builder.Configuration["Authentication:Mode"] ?? "Development";
if (builder.Environment.IsProduction() && authMode.Equals("Development", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Development authentication mode is forbidden in Production.");
}

if (authMode.Equals("Development", StringComparison.OrdinalIgnoreCase))
{
    builder.Services
        .AddAuthentication(DevelopmentAuthOptions.SchemeName)
        .AddScheme<DevelopmentAuthOptions, DevelopmentAuthHandler>(DevelopmentAuthOptions.SchemeName, _ => { });
}
else
{
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(opts =>
        {
            opts.Authority = builder.Configuration["Authentication:Authority"];
            opts.Audience = builder.Configuration["Authentication:Audience"] ?? "erp-api";
        });
}

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

// Rate Limiting (per-tenant sliding window)
builder.Services.AddRateLimiter(opts =>
{
    opts.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opts.AddSlidingWindowLimiter("api", o =>
    {
        o.PermitLimit = 120;
        o.Window = TimeSpan.FromMinutes(1);
        o.SegmentsPerWindow = 4;
        o.QueueLimit = 0;
    });
});

// Redis SignalR Backplane & DataProtection (when Cache:Provider == Redis)
var cacheProvider = builder.Configuration["Cache:Provider"] ?? "Memory";
if (cacheProvider.Equals("Redis", StringComparison.OrdinalIgnoreCase))
{
    var redisConn = builder.Configuration["Cache:RedisConnectionString"] ?? "localhost:6379";
    var mux = ConnectionMultiplexer.Connect(redisConn);
    builder.Services.AddSingleton<IConnectionMultiplexer>(mux);
    builder.Services.AddDataProtection()
        .PersistKeysToStackExchangeRedis(mux, "erp:dataprotection-keys");
    builder.Services.AddSignalR().AddStackExchangeRedis(redisConn);
}

// Health Checks
var healthChecks = builder.Services.AddHealthChecks()
    .AddCheck("self", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(), tags: ["live"]);

var dbProvider = builder.Configuration["Database:Provider"] ?? "PostgreSQL";
if (dbProvider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase))
{
    var dbConn = builder.Configuration.GetConnectionString("Database");
    if (!string.IsNullOrWhiteSpace(dbConn))
    {
        healthChecks.AddNpgSql(dbConn, name: "postgresql", tags: ["ready"]);
    }
}

if (cacheProvider.Equals("Redis", StringComparison.OrdinalIgnoreCase))
{
    var redisConn = builder.Configuration["Cache:RedisConnectionString"] ?? "localhost:6379";
    healthChecks.AddRedis(redisConn, name: "redis", tags: ["ready"]);
}

// OpenAPI & Blazor UI
builder.Services.AddOpenApi();
builder.Services.AddScoped<ToastService>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Ensure InMemory database is created for zero-dependency local dev
if (dbProvider.Equals("InMemory", StringComparison.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<FinanceDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<ProcurementDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<SalesDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<ManufacturingDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<QualityDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<SupplyChainDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<HrDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<ProjectsDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<SupportDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<AssetsDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<ComplianceDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>().Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantModuleMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/dev/switch-context", (
        HttpContext ctx,
        string? userId,
        string? name,
        string? permissions,
        Guid? tenantId,
        string? tenantCode,
        string? returnUrl) =>
    {
        var cookieOpts = new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Path = "/" };
        void SetOrDelete(string key, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) ctx.Response.Cookies.Delete(key);
            else ctx.Response.Cookies.Append(key, value, cookieOpts);
        }

        SetOrDelete("erp_dev_user", userId);
        SetOrDelete("erp_dev_name", name);
        SetOrDelete("erp_dev_permissions", permissions);
        SetOrDelete("erp_dev_tenant", tenantId?.ToString());
        SetOrDelete("erp_dev_tenant_code", tenantCode);

        var target = !string.IsNullOrWhiteSpace(returnUrl) && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//", StringComparison.Ordinal)
            ? returnUrl
            : "/";
        return Results.LocalRedirect(target);
    }).AllowAnonymous();
}

// OpenAPI + Scalar API docs
app.MapOpenApi();
app.MapScalarApiReference();

// Health endpoints
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready") }).AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();

// Module Minimal API endpoints
foreach (var module in modules)
{
    module.MapEndpoints(app);
}

// Blazor UI
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(
        typeof(ChartOfAccounts).Assembly,
        typeof(StockOverview).Assembly,
        typeof(PurchaseOrders).Assembly,
        typeof(Orders).Assembly,
        typeof(ProductionOrders).Assembly,
        typeof(Inspections).Assembly,
        typeof(Shipments).Assembly,
        typeof(Employees).Assembly,
        typeof(ProjectsPage).Assembly,
        typeof(TicketsPage).Assembly,
        typeof(AssetsPage).Assembly,
        typeof(CompliancePage).Assembly,
        typeof(AnalyticsDashboard).Assembly,
        typeof(PlatformPage).Assembly,
        typeof(Users).Assembly);

app.Run();

public partial class Program;
