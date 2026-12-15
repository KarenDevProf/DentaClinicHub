namespace DentClinicHub.SharedKernel;

/// <summary>Marks data that belongs to exactly one tenant. Tenant query filters apply to it (task 1.2).</summary>
public interface ITenantOwned
{
    TenantId TenantId { get; }
}
