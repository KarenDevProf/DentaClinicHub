using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Identity;
using DentaClinicHub.Infrastructure.Identity;
using DentaClinicHub.Infrastructure.HealthChecks;
using DentaClinicHub.Infrastructure.Maintenance;
using DentaClinicHub.Infrastructure.Outbox;
using DentaClinicHub.Infrastructure.Persistence;
using DentaClinicHub.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DentaClinicHub.Infrastructure;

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
        services.AddSingleton<Application.DataImport.ISpreadsheetFiles, DataImport.SpreadsheetFiles>();
        services.AddScoped<IResourceLocks, SqlResourceLocks>();

        services.Configure<KeycloakAdminOptions>(configuration.GetSection(KeycloakAdminOptions.Section));
        services.AddHttpClient<IIdentityProviderAdmin, KeycloakAdminClient>(c => c.Timeout = TimeSpan.FromSeconds(15));

        services.Configure<PatientDataProtectionOptions>(configuration.GetSection(PatientDataProtectionOptions.Section));
        services.AddSingleton<IPatientDataProtector, AesGcmPatientDataProtector>();

        // Task 4.6: private object storage and the virus scanner (ADR 0028).
        services.Configure<Files.FileStorageOptions>(configuration.GetSection(Files.FileStorageOptions.Section));
        services.AddSingleton<IFileStorage, Files.AzureBlobFileStorage>();
        services.Configure<Files.ClamAvOptions>(configuration.GetSection(Files.ClamAvOptions.Section));
        services.AddSingleton<IMalwareScanner, Files.ClamAvScanner>();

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

    /// <summary>
    /// Worker only: outbox delivery and platform cleanup (ADR 0018). The polling loop is optional so that tests can
    /// drive <see cref="OutboxDispatcher"/> by hand.
    /// </summary>
    public static IServiceCollection AddOutboxProcessing(this IServiceCollection services, IConfiguration configuration, bool runDispatcherLoop)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.Section));
        services.AddSingleton<OutboxDispatcher>();
        services.AddScoped<PlatformCleanup>();
        if (runDispatcherLoop)
        {
            services.AddHostedService<OutboxDispatcherService>();
        }

        return services;
    }
}
