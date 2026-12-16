using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Tenancy;

/// <summary>A user's membership in one tenant. Permissions come from the roles assigned to the membership.</summary>
public sealed class TenantMembership : Entity, ITenantOwned, IAuditable
{
    private readonly List<MembershipRole> _roles = [];

    private TenantMembership()
    {
    }

    public TenantMembership(Guid tenantId, Guid userId, DateTimeOffset nowUtc)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty)
        {
            throw new DomainException("Tenant and user are required.");
        }

        TenantId = tenantId;
        UserId = userId;
        Status = MembershipStatus.Invited;
        CreatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public MembershipStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<MembershipRole> Roles => _roles;

    public bool IsActive => Status == MembershipStatus.Active;

    public void Activate()
    {
        if (Status == MembershipStatus.Disabled)
        {
            throw new DomainException("A disabled membership cannot be activated; invite the user again.");
        }

        Status = MembershipStatus.Active;
    }

    public void Disable() => Status = MembershipStatus.Disabled;

    /// <summary>Gives access back to a disabled member (e.g. after a long leave) without a new invitation.</summary>
    public void Enable()
    {
        if (Status != MembershipStatus.Disabled)
        {
            throw new DomainException("Only a disabled member can be enabled.");
        }

        Status = MembershipStatus.Active;
    }

    /// <summary>Sends a new invitation to a disabled member. An active member cannot be invited again.</summary>
    public void Reinvite()
    {
        if (Status == MembershipStatus.Active)
        {
            throw new DomainException("User is already a member of this clinic.");
        }

        Status = MembershipStatus.Invited;
    }

    /// <summary>The invited user accepts. Only an invitation can be accepted.</summary>
    public void Accept()
    {
        if (Status != MembershipStatus.Invited)
        {
            throw new DomainException("There is no pending invitation.");
        }

        Status = MembershipStatus.Active;
    }

    public void AssignRole(Role role)
    {
        ArgumentNullException.ThrowIfNull(role);

        if (role.TenantId != TenantId)
        {
            throw new DomainException("Role belongs to another tenant.");
        }

        if (_roles.Exists(r => r.RoleId == role.Id))
        {
            return;
        }

        _roles.Add(new MembershipRole(TenantId, Id, role.Id));
    }

    public void RemoveRole(Guid roleId) => _roles.RemoveAll(r => r.RoleId == roleId);

    /// <summary>Replaces all roles. A member always keeps at least one role.</summary>
    public void SetRoles(IReadOnlyCollection<Role> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        if (roles.Count == 0)
        {
            throw new DomainValidationException("roles", ValidationCodes.Required, "At least one role is required.");
        }

        var wanted = roles.Select(r => r.Id).ToHashSet();
        _roles.RemoveAll(r => !wanted.Contains(r.RoleId));
        foreach (var role in roles)
        {
            AssignRole(role);
        }
    }
}

public enum MembershipStatus
{
    Invited = 0,
    Active = 1,
    Disabled = 2,
}

/// <summary>Role assigned to a membership (table UserRoles in spec section 18).</summary>
public sealed class MembershipRole : ITenantOwned
{
    private MembershipRole()
    {
    }

    internal MembershipRole(Guid tenantId, Guid membershipId, Guid roleId)
    {
        TenantId = tenantId;
        MembershipId = membershipId;
        RoleId = roleId;
    }

    public Guid TenantId { get; private set; }

    public Guid MembershipId { get; private set; }

    public Guid RoleId { get; private set; }
}
