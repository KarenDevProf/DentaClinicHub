using DentClinicHub.Application.Common;
using DentClinicHub.Application.Identity;
using DentClinicHub.Infrastructure.Identity;
using DentClinicHub.Infrastructure.HealthChecks;
using DentClinicHub.Infrastructure.Persistence;
using DentClinicHub.Infrastructure.Security;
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

        // Read lazily: build-time tools (OpenAPI document generation) build the host without a database.
        string ConnectionString() => configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'Database' is not configured.");

        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(
            ConnectionString(),
            sql => sql.EnableRetryOnFailure(3)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<DatabaseMigrator>();
        services.AddScoped<ITenantCounters, TenantCounters>();
        services.AddScoped<IResourceLocks, SqlResourceLocks>();

        services.Configure<KeycloakAdminOptions>(configuration.GetSection(KeycloakAdminOptions.Section));
        services.AddHttpClient<IIdentityProviderAdmin, KeycloakAdminClient>(c => c.Timeout = TimeSpan.FromSeconds(15));

        services.Configure<PatientDataProtectionOptions>(configuration.GetSection(PatientDataProtectionOptions.Section));
        services.AddSingleton<IPatientDataProtector, AesGcmPatientDataProtector>();

        services.AddHealthChecks()
            .Add(new HealthCheckRegistration(
                "sqlserver",
                _ => new SqlServerHealthCheck(ConnectionString()),
                HealthStatus.Unhealthy,
                [ReadyTag],
                TimeSpan.FromSeconds(5)))
            .AddDbContextCheck<AppDbContext>("database", HealthStatus.Unhealthy, [ReadyTag]);

        return services;
    }
}
