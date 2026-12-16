namespace DentaClinicHub.Domain.Platform;

/// <summary>
/// Per-clinic number sequence (patient card numbers; later invoices). Incremented atomically in the database by
/// <c>ITenantCounters</c>; never read through tenant queries. A failed save leaves a gap, a number is never reused.
/// </summary>
public sealed class TenantCounter
{
    public const string PatientNumber = "PatientNumber";
    public const int NameMaxLength = 64;

    private TenantCounter()
    {
        Name = string.Empty;
    }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; }

    public int Value { get; private set; }
}
