using DentClinicHub.Application.Common;
using DentClinicHub.Application.Tenancy;
using DentClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentClinicHub.Api.Cli;

/// <summary>Two fictional clinics with fictional staff. Synthetic data only (spec section 30).</summary>
internal static class DevSeed
{
    private static readonly (string Email, string Subject)[] DevUsers =
    [
        ("owner.kentron@demo.dentclinichub.test", "10000000-0000-4000-8000-000000000001"),
        ("doctor.kentron@demo.dentclinichub.test", "10000000-0000-4000-8000-000000000002"),
        ("reception.kentron@demo.dentclinichub.test", "10000000-0000-4000-8000-000000000003"),
        ("owner.arabkir@demo.dentclinichub.test", "10000000-0000-4000-8000-000000000004"),
        ("doctor.arabkir@demo.dentclinichub.test", "10000000-0000-4000-8000-000000000005"),
    ];

    public static async Task RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<IAppDbContext>();
        if (await db.Users.AnyAsync(u => u.Email == "owner.kentron@demo.dentclinichub.test", ct))
        {
            await Console.Out.WriteLineAsync("Dev seed already applied.");
            return;
        }

        var provisioning = services.GetRequiredService<TenantProvisioningService>();

        var kentron = await provisioning.CreateTenantAsync("Demo Dental Kentron", "owner.kentron@demo.dentclinichub.test", "Demo Owner Kentron", true, ct);
        await provisioning.AddMemberAsync(kentron, "doctor.kentron@demo.dentclinichub.test", "Demo Doctor Kentron", [RoleTemplates.Doctor], ct);
        await provisioning.AddMemberAsync(kentron, "reception.kentron@demo.dentclinichub.test", "Demo Receptionist Kentron", [RoleTemplates.Receptionist], ct);

        var arabkir = await provisioning.CreateTenantAsync("Demo Dental Arabkir", "owner.arabkir@demo.dentclinichub.test", "Demo Owner Arabkir", true, ct);
        await provisioning.AddMemberAsync(arabkir, "doctor.arabkir@demo.dentclinichub.test", "Demo Doctor Arabkir", [RoleTemplates.Doctor], ct);

        // Link to the dev users imported with infrastructure/keycloak/realm-dentclinichub.json (fixed ids).
        var issuer = services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Keycloak:Issuer"]
            ?? throw new InvalidOperationException("Keycloak:Issuer is not configured.");
        foreach (var (email, subject) in DevUsers)
        {
            var user = await db.Users.SingleAsync(u => u.Email == email, ct);
            user.LinkIdentity(issuer, subject);
        }

        await db.SaveChangesAsync(ct);
        await Console.Out.WriteLineAsync($"Seeded tenants: Kentron {kentron}, Arabkir {arabkir}");
    }
}
