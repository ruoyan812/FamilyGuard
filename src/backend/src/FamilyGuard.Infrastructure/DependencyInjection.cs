using FamilyGuard.Application.Abstractions;
using FamilyGuard.Infrastructure.Persistence;
using FamilyGuard.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FamilyGuard.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddScoped<IDeviceCertificateService, DeviceCertificateService>();

        var connectionString = config.GetConnectionString("Postgres");
        services.AddDbContext<AppDbContext>(options =>
        {
            if (!string.IsNullOrWhiteSpace(connectionString))
                options.UseNpgsql(connectionString);
            else
                options.UseInMemoryDatabase("FamilyGuard");
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<ITokenService, JwtTokenService>();

        // ---- Redis backplane（多实例部署）----
        // 配置了 Redis 时，连接注册表与幂等注册表切到 Redis 实现；
        // 未配置时保持单实例内存实现，行为与之前完全一致。
        var redisOptions = new RedisOptions();
        config.GetSection(RedisOptions.SectionName).Bind(redisOptions);
        if (string.IsNullOrWhiteSpace(redisOptions.ConnectionString))
            redisOptions.ConnectionString = config.GetConnectionString("Redis");
        if (string.IsNullOrWhiteSpace(redisOptions.ConnectionString))
            redisOptions.ConnectionString = Environment.GetEnvironmentVariable("REDIS_CONNECTION");

        services.AddSingleton(redisOptions);
        services.AddSingleton<IRedisBus, RedisBus>();

        if (!string.IsNullOrWhiteSpace(redisOptions.ConnectionString))
        {
            services.AddSingleton<IConnectionRegistry, RedisConnectionRegistry>();
            services.AddSingleton<IIdempotencyRegistry, RedisIdempotencyRegistry>();
        }
        else
        {
            services.AddSingleton<IConnectionRegistry, ConnectionRegistry>();
            services.AddSingleton<IIdempotencyRegistry, FamilyGuard.Application.Services.IdempotencyRegistry>();
        }

        return services;
    }
}
