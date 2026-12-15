using DentClinicHub.Application.Common;
using DentClinicHub.Application.Tenancy;
using DentClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentClinicHub.Api.Cli;

/// <summary>Two fictional clinics with fictional staff. Synthetic data only (spec section 30).</summary>
internal static class DevSeed
{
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

        await Console.Out.WriteLineAsync($"Seeded tenants: Kentron {kentron}, Arabkir {arabkir}");
    }
}
