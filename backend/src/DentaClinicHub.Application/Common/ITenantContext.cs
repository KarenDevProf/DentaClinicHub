namespace DentaClinicHub.Application.Common;

/// <summary>
/// The tenant and user of the current request (or background job). Scoped. Set only after membership has been
/// verified (API) or from a trusted job payload (Worker). Tenant-owned data is invisible while no tenant is set.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }

    Guid? UserId { get; }

    IReadOnlySet<string> Permissions { get; }

    bool HasPermission(string permission);

    void SetRequestContext(Guid tenantId, Guid userId, IReadOnlySet<string> permissions);

    /// <summary>
    /// Runs trusted code (CLI, provisioning, jobs) in the given tenant. Restores the previous tenant on dispose.
    /// Never call this with a tenant id taken from user input without a membership check.
    /// </summary>
    IDisposable UseTenant(Guid tenantId);
}

public sealed class TenantContext : ITenantContext
{
    private static readonly IReadOnlySet<string> NoPermissions = new HashSet<string>();

    public Guid? TenantId { get; private set; }

    public Guid? UserId { get; private set; }

    public IReadOnlySet<string> Permissions { get; private set; } = NoPermissions;

    public bool HasPermission(string permission) => Permissions.Contains(permission);

    public void SetRequestContext(Guid tenantId, Guid userId, IReadOnlySet<string> permissions)
    {
        if (TenantId is not null)
        {
            throw new InvalidOperationException("Tenant context is already set for this scope.");
        }

        TenantId = tenantId;
        UserId = userId;
        Permissions = permissions;
    }

    public IDisposable UseTenant(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant id must not be empty.", nameof(tenantId));
        }

        var previous = TenantId;
        TenantId = tenantId;
        return new Restore(() => TenantId = previous);
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
