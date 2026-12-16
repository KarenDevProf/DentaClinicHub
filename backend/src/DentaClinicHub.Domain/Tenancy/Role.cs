using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Tenancy;

/// <summary>A named set of permissions inside one tenant. New tenants get copies of <see cref="RoleTemplates"/>.</summary>
public sealed class Role : Entity, ITenantOwned, IAuditable
{
    public const int CodeMaxLength = 64;
    public const int NameMaxLength = 200;

    private readonly List<RolePermission> _permissions = [];

    private Role()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Role(Guid tenantId, string code, string name, bool isSystem)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainException("Tenant is required.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        TenantId = tenantId;
        Code = code.Trim();
        Name = name.Trim();
        IsSystem = isSystem;
    }

    public Guid TenantId { get; private set; }

    /// <summary>Stable code, e.g. "ClinicOwner". Unique within the tenant.</summary>
    public string Code { get; private set; }

    public string Name { get; private set; }

    /// <summary>Created from a template; cannot be deleted (permissions may still be edited by the clinic, phase 2).</summary>
    public bool IsSystem { get; private set; }

    public IReadOnlyCollection<RolePermission> Permissions => _permissions;

    public void Grant(string permission)
    {
        if (!Tenancy.Permissions.IsTenantPermission(permission))
        {
            throw new DomainException($"Unknown permission '{permission}'.");
        }

        if (_permissions.Exists(p => p.Permission == permission))
        {
            return;
        }

        _permissions.Add(new RolePermission(TenantId, Id, permission));
    }

    public void Revoke(string permission) => _permissions.RemoveAll(p => p.Permission == permission);
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711", Justification = "Domain term from spec section 18 (RolePermissions).")]
public sealed class RolePermission : ITenantOwned
{
    public const int PermissionMaxLength = 100;

    private RolePermission()
    {
        Permission = string.Empty;
    }

    internal RolePermission(Guid tenantId, Guid roleId, string permission)
    {
        TenantId = tenantId;
        RoleId = roleId;
        Permission = permission;
    }

    public Guid TenantId { get; private set; }

    public Guid RoleId { get; private set; }

    public string Permission { get; private set; }
}
