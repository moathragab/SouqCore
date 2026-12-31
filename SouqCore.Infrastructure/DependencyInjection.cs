using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SouqCore.Application.Abstractions;
using SouqCore.Infrastructure.BackgroundJobs;
using SouqCore.Infrastructure.Persistence;
using SouqCore.Infrastructure.Security;
using SouqCore.Infrastructure.Services;
using StackExchange.Redis;

namespace SouqCore.Infrastructure;

/// <summary>
/// Dependency injection registration for SouqCore Infrastructure services, persistence, Redis, Stripe, and Hangfire.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddSouqCoreInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var pgConn = ConnectionStringHelpers.ResolvePostgresConnectionString(configuration);
        services.AddDbContext<SouqCoreDbContext>((sp, options) =>
        {
            var resolvedPgConn = ConnectionStringHelpers.ResolvePostgresConnectionString(sp.GetRequiredService<IConfiguration>());
            options.UseNpgsql(resolvedPgConn, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(SouqCoreDbContext).Assembly.FullName);
                npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(3), errorCodesToAdd: null);
            });
        });

        // Repositories & UnitOfWork
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IUserRepository, EfUserRepository>();
        services.AddScoped<IRefreshTokenRepository, EfRefreshTokenRepository>();
        services.AddScoped<IVendorStoreRepository, EfVendorStoreRepository>();
        services.AddScoped<IProductRepository, EfProductRepository>();
        services.AddScoped<IInventoryRepository, EfInventoryRepository>();
        services.AddScoped<ICartRepository, EfCartRepository>();
        services.AddScoped<IOrderRepository, EfOrderRepository>();
        services.AddScoped<ILedgerRepository, EfLedgerRepository>();
        services.AddScoped<IReliabilityRepository, EfReliabilityRepository>();
        services.AddScoped<INotificationRepository, EfNotificationRepository>();
        services.AddScoped<ICustomerAddressRepository, EfCustomerAddressRepository>();
        services.AddScoped<IWishlistRepository, EfWishlistRepository>();
        services.AddScoped<IProductReviewRepository, EfProductReviewRepository>();
        services.AddScoped<ICouponRepository, EfCouponRepository>();
        services.AddScoped<IPlatformSettingRepository, EfPlatformSettingRepository>();

        // Redis (graceful fallback to in-memory cache/lock if unconfigured)
        var redisOptions = ConnectionStringHelpers.ResolveRedisOptions(configuration);
        if (redisOptions is not null)
        {
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));
            services.AddStackExchangeRedisCache(o => o.ConfigurationOptions = redisOptions);
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        // Security, Clock, External Services & Dapper Health
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IDemoAuthOptions, DemoAuthOptions>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();
        services.AddSingleton<IDistributedLockService, RedisDistributedLockService>();
        services.AddSingleton<IStripeGateway, StripeGateway>();
        services.AddHttpClient<IPaymobGateway, PaymobGateway>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(20);
        });
        services.AddSingleton<IMediaStorageService, CloudinaryMediaStorageService>();
        services.AddScoped<IInfrastructureHealthReader, DapperHealthReader>();
        services.TryAddScoped<IRealtimeNotifier, NoOpRealtimeNotifier>();

        // Background Jobs (Hangfire over PostgreSQL when enabled)
        services.AddScoped<ReservationExpiryJob>();
        services.AddScoped<OutboxProcessorJob>();

        var hangfireEnabled = !string.Equals(configuration["Hangfire:Enabled"], "false", StringComparison.OrdinalIgnoreCase);
        if (hangfireEnabled)
        {
            var hangfireConn = ConnectionStringHelpers.CreateHangfirePostgresConnectionString(pgConn, maxPoolSize: 5);
            services.AddHangfire(hf => hf
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                .UsePostgreSqlStorage(
                    o => o.UseNpgsqlConnection(hangfireConn),
                    new PostgreSqlStorageOptions
                    {
                        QueuePollInterval = TimeSpan.FromSeconds(30),
                        InvisibilityTimeout = TimeSpan.FromMinutes(5),
                        DistributedLockTimeout = TimeSpan.FromMinutes(2)
                    }));

            services.AddHangfireServer(options =>
            {
                options.WorkerCount = 2;
                options.SchedulePollingInterval = TimeSpan.FromSeconds(30);
            });
        }

        return services;
    }
}
