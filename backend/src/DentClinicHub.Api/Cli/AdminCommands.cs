using DentClinicHub.Application.Tenancy;
using DentClinicHub.Infrastructure.Persistence;

namespace DentClinicHub.Api.Cli;

/// <summary>
/// Operator commands, run with the API binary instead of starting the web host:
///   migrate                                   apply EF Core migrations
///   tenants create "Name" owner@email "Owner Name"   create and activate a clinic with its owner (v2.1 §5)
///   seed-dev                                  two fictional clinics for local development (Development only)
/// </summary>
internal static class AdminCommands
{
    public static bool IsCommand(string[] args) =>
        args.Length > 0 && args[0] is "migrate" or "tenants" or "seed-dev";

    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var ct = app.Lifetime.ApplicationStopping;

        switch (args)
        {
            case ["migrate"]:
                await services.GetRequiredService<DatabaseMigrator>().MigrateAsync(ct);
                return 0;

            case ["tenants", "create", var name, var ownerEmail, var ownerName]:
                var id = await services.GetRequiredService<TenantProvisioningService>()
                    .CreateTenantAsync(name, ownerEmail, ownerName, activate: true, ct);
                await Console.Out.WriteLineAsync($"Tenant created: {id}");
                return 0;

            case ["seed-dev"] when app.Environment.IsDevelopment():
                await DevSeed.RunAsync(services, ct);
                return 0;

            default:
                await Console.Error.WriteLineAsync("Usage: migrate | tenants create <name> <owner-email> <owner-name> | seed-dev (Development)");
                return 2;
        }
    }
}
