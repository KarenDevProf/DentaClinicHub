using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Tenancy;

/// <summary>Read side of the tenancy module. All tenant-scoped queries rely on the tenant query filter.</summary>
public sealed class TenancyQueries(IAppDbContext db, ITenantContext tenantContext)
{
    /// <summary>Tenants where the user has an active membership. Used by the clinic selector.</summary>
    public async Task<IReadOnlyList<MyTenantResponse>> GetMyTenantsAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Cross-tenant by nature, restricted to the caller's own memberships.
        return await db.Memberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(m => m.UserId == userId && m.Status == MembershipStatus.Active)
            .Join(db.Tenants.Where(t => t.Status == TenantStatus.Active), m => m.TenantId, t => t.Id,
                (m, t) => new { Tenant = t, MembershipId = m.Id })
            .OrderBy(x => x.Tenant.Name)
            .Select(x => new MyTenantResponse(
                x.Tenant.Id,
                x.Tenant.Name,
                db.Roles.IgnoreQueryFilters()
                    .Where(r => r.TenantId == x.Tenant.Id && db.Memberships.IgnoreQueryFilters()
                        .Any(m => m.Id == x.MembershipId && m.Roles.Any(mr => mr.RoleId == r.Id)))
                    .Select(r => r.Code)
                    .ToList()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TenantResponse> GetCurrentTenantAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        var tenant = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new TenantResponse(t.Id, t.Name, t.Status.ToString(), t.DefaultLocale, t.TimeZoneId, t.Currency))
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var permissions = tenantContext.Permissions.Order(StringComparer.Ordinal).ToList();
        return tenant is null ? throw new NotFoundException() : tenant with { MyPermissions = permissions };
    }

    public async Task<IReadOnlyList<MemberResponse>> GetMembersAsync(CancellationToken cancellationToken)
    {
        RequireTenant();
        return await db.Memberships.AsNoTracking()
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { m, u })
            .OrderBy(x => x.u.DisplayName)
            .Select(x => new MemberResponse(
                x.m.Id,
                x.u.Id,
                x.u.DisplayName,
                x.u.Email,
                x.m.Status.ToString(),
                db.Roles.Where(r => x.m.Roles.Any(mr => mr.RoleId == r.Id)).Select(r => r.Code).ToList()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RoleResponse>> GetRolesAsync(CancellationToken cancellationToken)
    {
        RequireTenant();
        return await db.Roles.AsNoTracking()
            .OrderBy(r => r.Code)
            .Select(r => new RoleResponse(r.Id, r.Code, r.Name, r.IsSystem,
                r.Permissions.OrderBy(p => p.Permission).Select(p => p.Permission).ToList()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AuditLogEntryResponse>> GetAuditLogAsync(int take, CancellationToken cancellationToken)
    {
        RequireTenant();
        take = Math.Clamp(take, 1, 200);
        return await db.AuditLog.AsNoTracking()
            .OrderByDescending(a => a.Id)
            .Take(take)
            .Select(a => new AuditLogEntryResponse(a.Id, a.OccurredAtUtc, a.UserId, a.Action, a.EntityType, a.EntityId, a.ChangedProperties))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private Guid RequireTenant() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");
}
