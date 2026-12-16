namespace DentaClinicHub.SharedKernel;

/// <summary>
/// Data that belongs to exactly one tenant (clinic organization).
/// The DbContext applies a global query filter on <see cref="TenantId"/> and refuses to save
/// such an entity for any tenant other than the current one.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
