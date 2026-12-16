namespace DentaClinicHub.Application.Common;

/// <summary>Atomic per-clinic sequences (see <see cref="Domain.Platform.TenantCounter"/>). Safe across API instances.</summary>
public interface ITenantCounters
{
    Task<int> NextAsync(Guid tenantId, string name, CancellationToken cancellationToken);
}
