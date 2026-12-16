using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Identity;
using DentaClinicHub.Application.Tenancy;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using DentaClinicHub.Infrastructure.Persistence;

namespace DentaClinicHub.Api.Cli;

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

    private static async Task<bool> LinkOwnerAsync(IServiceProvider services, string ownerEmail, CancellationToken ct)
    {
        var db = services.GetRequiredService<IAppDbContext>();
        var email = User.NormalizeEmail(ownerEmail);
        var owner = await db.Users.SingleAsync(u => u.Email == email, ct);
        var created = await services.GetRequiredService<IdentityLinkService>().EnsureLinkedAsync(owner, ct);
        await db.SaveChangesAsync(ct);
        return created is not null
            && await services.GetRequiredService<IIdentityProviderAdmin>().SendAccountSetupEmailAsync(created, ct);
    }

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
                var emailSent = await LinkOwnerAsync(services, ownerEmail, ct);
                await Console.Out.WriteLineAsync(emailSent
                    ? "Owner account created in Keycloak; setup email sent."
                    : "Owner linked to an existing Keycloak account (or the setup email could not be sent).");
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
