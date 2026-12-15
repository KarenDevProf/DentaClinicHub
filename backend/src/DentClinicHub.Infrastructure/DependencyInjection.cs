using DentClinicHub.Application.Common;
using DentClinicHub.Application.Identity;
using DentClinicHub.Infrastructure.Identity;
using DentClinicHub.Infrastructure.HealthChecks;
using DentClinicHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DentClinicHub.Infrastructure;

public static class DependencyInjection
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'Database' is not configured.");

        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(
            connectionString,
            sql => sql.EnableRetryOnFailure(3)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<DatabaseMigrator>();

        services.Configure<KeycloakAdminOptions>(configuration.GetSection(KeycloakAdminOptions.Section));
        services.AddHttpClient<IIdentityProviderAdmin, KeycloakAdminClient>(c => c.Timeout = TimeSpan.FromSeconds(15));

        services.AddHealthChecks()
            .Add(new HealthCheckRegistration(
                "sqlserver",
                _ => new SqlServerHealthCheck(connectionString),
                HealthStatus.Unhealthy,
                [ReadyTag],
                TimeSpan.FromSeconds(5)))
            .AddDbContextCheck<AppDbContext>("database", HealthStatus.Unhealthy, [ReadyTag]);

        return services;
    }
}
