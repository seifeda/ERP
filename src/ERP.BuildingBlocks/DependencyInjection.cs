using ERP.BuildingBlocks.Caching;
using ERP.BuildingBlocks.Clock;
using ERP.BuildingBlocks.Messaging;
using ERP.BuildingBlocks.Persistence;
using ERP.BuildingBlocks.Security;
using ERP.BuildingBlocks.Web;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.BuildingBlocks;

public static class DependencyInjection
{
    public static IServiceCollection AddBuildingBlocks(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<ITenantContext, HttpTenantContext>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<ISender, Dispatcher>();
        services.AddSingleton<IDistributedLockProvider, PostgresAdvisoryLockProvider>();
        services.AddScoped<TenantConnectionInterceptor>();

        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();

        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

        services.Configure<MessagingOptions>(configuration.GetSection(MessagingOptions.SectionName));
        var transport = configuration[$"{MessagingOptions.SectionName}:Transport"] ?? "InProcess";
        if (transport.Equals("Kafka", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IEventBus, KafkaEventBus>();
        }
        else
        {
            services.AddSingleton<IEventBus, InProcessEventBus>();
        }

        services.Configure<CacheOptions>(configuration.GetSection(CacheOptions.SectionName));
        var cacheProvider = configuration[$"{CacheOptions.SectionName}:Provider"] ?? "Memory";
        if (cacheProvider.Equals("Redis", StringComparison.OrdinalIgnoreCase))
        {
            var redisConn = configuration[$"{CacheOptions.SectionName}:RedisConnectionString"] ?? "localhost:6379";
            services.AddStackExchangeRedisCache(opts =>
            {
                opts.Configuration = redisConn;
                opts.InstanceName = configuration[$"{CacheOptions.SectionName}:InstanceName"] ?? "erp:";
            });
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        services.AddSingleton<ICacheService, DistributedCacheService>();
        services.AddSingleton<IOutboxDbContextAccessor, OutboxDbContextRegistry>();
        services.AddHostedService<OutboxRelayService>();

        return services;
    }

    public static IServiceCollection AddModuleDbContext<TDbContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string schema)
        where TDbContext : ModuleDbContext
    {
        services.AddDbContext<TDbContext>((sp, options) =>
        {
            var provider = configuration["Database:Provider"] ?? "PostgreSQL";
            if (provider.Equals("InMemory", StringComparison.OrdinalIgnoreCase))
            {
                var dbName = configuration["Database:InMemoryName"] ?? "ERP_Dev";
                options.UseInMemoryDatabase($"{dbName}_{schema}");
            }
            else
            {
                var connString = configuration.GetConnectionString("Database")
                    ?? throw new InvalidOperationException("ConnectionStrings:Database is required when Database:Provider is PostgreSQL.");

                options.UseNpgsql(connString, npgsql =>
                {
                    npgsql.MigrationsHistoryTable(HistoryRepository.DefaultTableName, schema);
                });
                options.UseSnakeCaseNamingConvention();
                options.AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>());
            }
        });

        services.AddSingleton(new OutboxDbContextEntry(typeof(TDbContext)));
        return services;
    }
}
