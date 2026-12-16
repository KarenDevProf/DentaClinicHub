using DentaClinicHub.Application.Common;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Tenancy;

public sealed record TenantAccess(Guid TenantId, Guid UserId, IReadOnlySet<string> Permissions);

/// <summary>Decides whether a user may act inside a tenant and with which permissions.</summary>
public sealed class TenantAccessService(IAppDbContext db)
{
    /// <summary>
    /// Returns access only for an active, non-disabled user with an active membership in an active tenant.
    /// Otherwise null — the caller answers 404 so that foreign tenants are not disclosed.
    /// </summary>
    public async Task<TenantAccess?> ResolveAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken)
    {
        // The tenant context is not set yet, so this one lookup has to bypass the tenant filter.
        // It is restricted to the given user and tenant.
        var membership = await db.Memberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.UserId == userId && m.Status == MembershipStatus.Active)
            .Where(m => db.Tenants.Any(t => t.Id == tenantId && t.Status == TenantStatus.Active))
            .Where(m => db.Users.Any(u => u.Id == userId && !u.IsDisabled))
            .Select(m => new { m.Id })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (membership is null)
        {
            return null;
        }

        var permissions = await db.Roles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId)
            .Where(r => db.Memberships.IgnoreQueryFilters()
                .Any(m => m.Id == membership.Id && m.Roles.Any(mr => mr.RoleId == r.Id)))
            .SelectMany(r => r.Permissions.Select(p => p.Permission))
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new TenantAccess(tenantId, userId, permissions.ToHashSet(StringComparer.Ordinal));
    }
}
