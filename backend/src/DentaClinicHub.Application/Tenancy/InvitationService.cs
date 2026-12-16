using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Identity;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Tenancy;

/// <summary>Staff invitations: a clinic invites a person by email; the person accepts after signing in.</summary>
public sealed class InvitationService(
    IAppDbContext db,
    ITenantContext tenantContext,
    IdentityLinkService identityLink,
    IIdentityProviderAdmin idp,
    TimeProvider clock)
{
    /// <summary>Invites a person to the current tenant. Requires the tenant context (Employees.Manage checked by the API).</summary>
    public async Task<InvitationResponse> InviteAsync(InviteMemberRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

        var roleCodes = (request.Roles ?? []).Distinct(StringComparer.Ordinal).ToList();
        if (roleCodes.Count == 0)
        {
            throw new Domain.DomainValidationException("At least one role is required.");
        }

        var roles = await db.Roles.Include(r => r.Permissions)
            .Where(r => roleCodes.Contains(r.Code)).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (roles.Count != roleCodes.Count)
        {
            throw new Domain.DomainValidationException("Unknown role.");
        }

        // No privilege escalation: a member can only hand out permissions they hold themselves.
        if (roles.SelectMany(r => r.Permissions).Any(p => !tenantContext.HasPermission(p.Permission)))
        {
            throw new ForbiddenException("You cannot assign a role with permissions you do not have.");
        }

        var now = clock.GetUtcNow();
        var email = User.NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            user = new User(email, request.DisplayName, now);
            db.Users.Add(user);
        }

        var newIdpUser = await identityLink.EnsureLinkedAsync(user, cancellationToken).ConfigureAwait(false);

        var membership = await db.Memberships.Include(m => m.Roles)
            .SingleOrDefaultAsync(m => m.UserId == user.Id, cancellationToken).ConfigureAwait(false);
        if (membership is null)
        {
            membership = new TenantMembership(tenantId, user.Id, now);
            db.Memberships.Add(membership);
        }
        else
        {
            membership.Reinvite();
        }

        foreach (var role in roles)
        {
            membership.AssignRole(role);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var emailSent = newIdpUser is not null
            && await idp.SendAccountSetupEmailAsync(newIdpUser, cancellationToken).ConfigureAwait(false);

        return new InvitationResponse(membership.Id, user.Id, membership.Status.ToString(), newIdpUser is not null, emailSent);
    }

    /// <summary>Pending invitations of the signed-in user (not tenant-scoped).</summary>
    public async Task<IReadOnlyList<PendingInvitationResponse>> GetMyInvitationsAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Cross-tenant by nature, restricted to the caller's own memberships.
        return await db.Memberships.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.UserId == userId && m.Status == MembershipStatus.Invited)
            .Join(db.Tenants.Where(t => t.Status == TenantStatus.Active), m => m.TenantId, t => t.Id,
                (m, t) => new { t.Id, t.Name, m.CreatedAtUtc })
            .OrderBy(x => x.Name)
            .Select(x => new PendingInvitationResponse(x.Id, x.Name, x.CreatedAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Accepts the signed-in user's invitation to a tenant. 404 when there is none.</summary>
    public async Task AcceptAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken)
    {
        // Verify first that this user really has an invitation there; only then switch into that tenant.
        var invited = await db.Memberships.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(m => m.TenantId == tenantId && m.UserId == userId && m.Status == MembershipStatus.Invited, cancellationToken)
            .ConfigureAwait(false);
        if (!invited || !await db.Tenants.AnyAsync(t => t.Id == tenantId && t.Status == TenantStatus.Active, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }

        using (tenantContext.UseTenant(tenantId))
        {
            var membership = await db.Memberships.SingleAsync(m => m.UserId == userId, cancellationToken).ConfigureAwait(false);
            membership.Accept();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
