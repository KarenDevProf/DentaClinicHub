namespace DentaClinicHub.Application.Common;

/// <summary>
/// Runs work in one database transaction that holds exclusive locks on named resources (a doctor, a chair) until it
/// commits (spec 13: sp_getapplock, LockOwner = Transaction). Locks are taken in a fixed order, so two bookings of the
/// same resources cannot deadlock, and they work across API instances. Everything the work reads to decide must be read
/// inside it. A lock that cannot be taken in time throws <c>SlotUnavailableException</c> ("busy").
/// </summary>
public interface IResourceLocks
{
    Task<T> RunLockedAsync<T>(IReadOnlyCollection<string> resources, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}

/// <summary>Lock names. Scoped by clinic: the same doctor in two clinics has two memberships (spec 09).</summary>
public static class LockKeys
{
    public static string Doctor(Guid tenantId, Guid membershipId) => $"dch:{tenantId:N}:doctor:{membershipId:N}";

    public static string Chair(Guid tenantId, Guid chairId) => $"dch:{tenantId:N}:chair:{chairId:N}";

    /// <summary>One import of a kind at a time per clinic, so two files cannot both pass the duplicate checks.</summary>
    public static string Import(Guid tenantId, string kind) => $"dch:{tenantId:N}:import:{kind}";

    /// <summary>One save of a patient's medical history at a time, so two versions cannot get the same number.</summary>
    public static string MedicalHistory(Guid tenantId, Guid patientId) => $"dch:{tenantId:N}:medical-history:{patientId:N}";

    /// <summary>One save of a tooth at a time (task 4.3), so two versions of it cannot get the same number.</summary>
    public static string Tooth(Guid tenantId, Guid patientId, int tooth) => $"dch:{tenantId:N}:tooth:{patientId:N}:{tooth}";

    /// <summary>One change of a treatment plan at a time (task 4.5): items, statuses and the history stay consistent.</summary>
    public static string TreatmentPlan(Guid tenantId, Guid planId) => $"dch:{tenantId:N}:plan:{planId:N}";
}
