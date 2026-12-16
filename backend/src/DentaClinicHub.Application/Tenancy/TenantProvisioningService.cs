using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Tenancy;

/// <summary>
/// Creates a clinic organization with default roles and its owner. Until phase 7 this is run only by the platform
/// operator (CLI command), see v2.1 §5.
/// </summary>
public sealed class TenantProvisioningService(IAppDbContext db, ITenantContext tenantContext, TimeProvider clock)
{
    public async Task<Guid> CreateTenantAsync(
        string tenantName,
        string ownerEmail,
        string ownerDisplayName,
        bool activate,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var email = User.NormalizeEmail(ownerEmail);

        var owner = await db.Users.SingleOrDefaultAsync(u => u.Email == email, cancellationToken).ConfigureAwait(false);
        if (owner is null)
        {
            owner = new User(email, ownerDisplayName, now);
            db.Users.Add(owner);
        }

        var tenant = new Tenant(tenantName, now);
        if (activate)
        {
            tenant.Activate();
        }

        db.Tenants.Add(tenant);

        using (tenantContext.UseTenant(tenant.Id))
        {
            var roles = RoleTemplates.All.Select(t => RoleTemplates.CreateRole(tenant.Id, t)).ToList();
            db.Roles.AddRange(roles);

            var membership = new TenantMembership(tenant.Id, owner.Id, now);
            membership.Activate();
            membership.AssignRole(roles.Single(r => r.Code == RoleTemplates.ClinicOwner));
            db.Memberships.Add(membership);

            // Every clinic starts with one branch named after it; the owner fills in address and hours (task 2.1).
            db.Branches.Add(new Branch(tenant.Id, new BranchDetails(tenant.Name, null, null, null, null), null, now));

            // The ten standard service categories of spec section 07 (task 2.5).
            db.ServiceCategories.AddRange(ServiceCategory.CreateStandard(tenant.Id));

            db.OutboxMessages.Add(new OutboxMessage(
                tenant.Id,
                "tenancy.tenant-created",
                JsonSerializer.Serialize(new { tenantId = tenant.Id, ownerUserId = owner.Id }),
                now));

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return tenant.Id;
    }

    /// <summary>Adds an existing or new user to the tenant with the given role codes. Membership starts active.</summary>
    public async Task<Guid> AddMemberAsync(
        Guid tenantId,
        string email,
        string displayName,
        IReadOnlyCollection<string> roleCodes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roleCodes);

        var now = clock.GetUtcNow();
        var normalized = User.NormalizeEmail(email);

        using (tenantContext.UseTenant(tenantId))
        {
            if (!await db.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken).ConfigureAwait(false))
            {
                throw new NotFoundException("Tenant not found.");
            }

            var user = await db.Users.SingleOrDefaultAsync(u => u.Email == normalized, cancellationToken).ConfigureAwait(false);
            if (user is null)
            {
                user = new User(normalized, displayName, now);
                db.Users.Add(user);
            }

            var roles = await db.Roles.Where(r => roleCodes.Contains(r.Code)).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (roles.Count != roleCodes.Distinct().Count())
            {
                throw new NotFoundException("Role not found.");
            }

            var membership = await db.Memberships.Include(m => m.Roles)
                .SingleOrDefaultAsync(m => m.UserId == user.Id, cancellationToken).ConfigureAwait(false);
            if (membership is null)
            {
                membership = new TenantMembership(tenantId, user.Id, now);
                membership.Activate();
                db.Memberships.Add(membership);
            }

            foreach (var role in roles)
            {
                membership.AssignRole(role);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return user.Id;
        }
    }
}
