using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Staff;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Staff;

/// <summary>
/// Clinic members after the invitation (task 2.3): roles, disabling and restoring access, work profile.
/// Rules for roles and access: a caller changes only members whose permissions they hold themselves (no escalation, an
/// admin cannot touch the owner); the clinic always keeps an active owner; nobody disables their own access.
/// The work profile grants nothing, so Employees.Manage is enough to edit it (an admin sets up doctors).
/// </summary>
public sealed class StaffService(IAppDbContext db, ITenantContext tenantContext)
{
    public async Task<MemberDetailsResponse> GetMemberAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        var membership = await LoadAsync(membershipId, cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(membership, cancellationToken).ConfigureAwait(false);
    }

    public async Task<MemberDetailsResponse> SetRolesAsync(Guid membershipId, SetMemberRolesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var membership = await LoadAsync(membershipId, cancellationToken).ConfigureAwait(false);
        await EnsureCanManageAsync(membership, cancellationToken).ConfigureAwait(false);

        var codes = (request.Roles ?? []).Distinct(StringComparer.Ordinal).ToList();
        var roles = await db.Roles.Include(r => r.Permissions)
            .Where(r => codes.Contains(r.Code)).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (roles.Count != codes.Count)
        {
            throw new DomainValidationException("roles", ValidationCodes.Invalid, "Unknown role.");
        }

        EnsureCallerHolds(roles);
        if (!roles.Exists(r => r.Code == RoleTemplates.ClinicOwner))
        {
            await EnsureAnotherOwnerAsync(membership, "roles", cancellationToken).ConfigureAwait(false);
        }

        membership.SetRoles(roles);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(membership, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Disables access (also cancels a pending invitation) or gives it back.</summary>
    public async Task<MemberDetailsResponse> SetAccessAsync(Guid membershipId, bool enabled, CancellationToken cancellationToken)
    {
        var membership = await LoadAsync(membershipId, cancellationToken).ConfigureAwait(false);
        await EnsureCanManageAsync(membership, cancellationToken).ConfigureAwait(false);

        if (enabled && membership.Status == MembershipStatus.Disabled)
        {
            membership.Enable();
        }
        else if (!enabled && membership.Status != MembershipStatus.Disabled)
        {
            if (membership.UserId == tenantContext.UserId)
            {
                throw new DomainValidationException("status", ValidationCodes.Self, "You cannot disable your own access.");
            }

            await EnsureAnotherOwnerAsync(membership, "status", cancellationToken).ConfigureAwait(false);
            membership.Disable();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(membership, cancellationToken).ConfigureAwait(false);
    }

    public async Task<MemberDetailsResponse> UpdateProfileAsync(Guid membershipId, SaveEmployeeProfileRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var membership = await LoadAsync(membershipId, cancellationToken).ConfigureAwait(false);

        var employee = await db.Employees.Include(e => e.Branches)
            .SingleOrDefaultAsync(e => e.MembershipId == membershipId, cancellationToken).ConfigureAwait(false);
        if (employee is null)
        {
            employee = new Employee(membership.TenantId, membership.Id);
            db.Employees.Add(employee);
        }

        var branchIds = (request.BranchIds ?? []).Distinct().ToList();
        var assigned = employee.Branches.Select(b => b.BranchId).ToHashSet();

        // A new assignment must be an active branch of this clinic; an existing one may stay after the branch is archived.
        var known = await db.Branches.Where(b => branchIds.Contains(b.Id) && (!b.IsArchived || assigned.Contains(b.Id)))
            .CountAsync(cancellationToken).ConfigureAwait(false);
        if (known != branchIds.Count)
        {
            throw new DomainValidationException("branchIds", ValidationCodes.Invalid, "Unknown or archived branch.");
        }

        var removed = assigned.Where(id => !branchIds.Contains(id)).ToList();
        if (removed.Count > 0 && await db.DoctorShifts.AnyAsync(s => s.MembershipId == membershipId && removed.Contains(s.BranchId), cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("branchIds", ValidationCodes.HasShifts, "Remove the doctor's work periods in that branch first.");
        }

        employee.Update(request.Phone, request.JobTitle, branchIds, request.Specializations ?? [], request.CalendarColor);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(membership, cancellationToken).ConfigureAwait(false);
    }

    private async Task<TenantMembership> LoadAsync(Guid membershipId, CancellationToken cancellationToken) =>
        await db.Memberships.Include(m => m.Roles)
            .SingleOrDefaultAsync(m => m.Id == membershipId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private async Task<bool> CanManageAsync(TenantMembership membership, CancellationToken cancellationToken)
    {
        if (!tenantContext.HasPermission(Permissions.EmployeesManage))
        {
            return false;
        }

        var roleIds = membership.Roles.Select(r => r.RoleId).ToList();
        var permissions = await db.Roles.Where(r => roleIds.Contains(r.Id))
            .SelectMany(r => r.Permissions.Select(p => p.Permission))
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return permissions.TrueForAll(tenantContext.HasPermission);
    }

    private async Task EnsureCanManageAsync(TenantMembership membership, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(membership, cancellationToken).ConfigureAwait(false))
        {
            throw new ForbiddenException("You cannot change a member who has permissions you do not have.");
        }
    }

    private void EnsureCallerHolds(IEnumerable<Role> roles)
    {
        if (roles.SelectMany(r => r.Permissions).Any(p => !tenantContext.HasPermission(p.Permission)))
        {
            throw new ForbiddenException("You cannot assign a role with permissions you do not have.");
        }
    }

    /// <summary>Called before a change that takes the owner role or access away from the member.</summary>
    private async Task EnsureAnotherOwnerAsync(TenantMembership membership, string field, CancellationToken cancellationToken)
    {
        var ownerRoleId = await db.Roles.Where(r => r.Code == RoleTemplates.ClinicOwner)
            .Select(r => r.Id).SingleAsync(cancellationToken).ConfigureAwait(false);
        var isActiveOwner = membership.Status == MembershipStatus.Active && membership.Roles.Any(r => r.RoleId == ownerRoleId);
        if (!isActiveOwner)
        {
            return;
        }

        var anotherOwner = await db.Memberships
            .AnyAsync(m => m.Id != membership.Id && m.Status == MembershipStatus.Active && m.Roles.Any(r => r.RoleId == ownerRoleId), cancellationToken)
            .ConfigureAwait(false);
        if (!anotherOwner)
        {
            throw new DomainValidationException(field, ValidationCodes.LastOwner, "The clinic must keep at least one active owner.");
        }
    }

    private async Task<MemberDetailsResponse> ToResponseAsync(TenantMembership membership, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == membership.UserId, cancellationToken).ConfigureAwait(false);
        var roleIds = membership.Roles.Select(r => r.RoleId).ToList();
        var roleCodes = await db.Roles.AsNoTracking().Where(r => roleIds.Contains(r.Id))
            .OrderBy(r => r.Code).Select(r => r.Code).ToListAsync(cancellationToken).ConfigureAwait(false);
        var employee = await db.Employees.AsNoTracking().Include(e => e.Branches)
            .SingleOrDefaultAsync(e => e.MembershipId == membership.Id, cancellationToken).ConfigureAwait(false);

        var profile = employee is null
            ? new EmployeeProfileResponse(null, null, [], [], null)
            : new EmployeeProfileResponse(
                employee.Phone,
                employee.JobTitle,
                [.. employee.Branches.Select(b => b.BranchId).Order()],
                [.. employee.Specializations],
                employee.CalendarColor);

        return new MemberDetailsResponse(
            membership.Id,
            user.Id,
            user.DisplayName,
            user.Email,
            membership.Status.ToString(),
            roleCodes,
            roleCodes.Contains(RoleTemplates.Doctor),
            membership.UserId == tenantContext.UserId,
            await CanManageAsync(membership, cancellationToken).ConfigureAwait(false),
            tenantContext.HasPermission(Permissions.EmployeesManage),
            tenantContext.HasPermission(Permissions.EmployeesManage) || membership.UserId == tenantContext.UserId,
            profile);
    }
}
