using DentClinicHub.SharedKernel;

namespace DentClinicHub.Domain.Tenancy;

/// <summary>A clinic organization. Root of tenant isolation: every private record carries its Id as TenantId.</summary>
public sealed class Tenant : Entity, IAuditable
{
    public const int NameMaxLength = 200;

    private Tenant()
    {
        Name = string.Empty;
    }

    public Tenant(string name, DateTimeOffset nowUtc)
    {
        Name = ValidateName(name);
        Status = TenantStatus.PendingActivation;
        CreatedAtUtc = nowUtc;
    }

    public string Name { get; private set; }

    public TenantStatus Status { get; private set; }

    /// <summary>Default UI and document language. Armenian by default (v2.1 §2.7).</summary>
    public string DefaultLocale { get; private set; } = "hy-AM";

    public string TimeZoneId { get; private set; } = "Asia/Yerevan";

    /// <summary>MVP supports AMD only (v2.1 §3.4).</summary>
    public string Currency { get; private set; } = "AMD";

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public void Rename(string name) => Name = ValidateName(name);

    public void Activate()
    {
        if (Status == TenantStatus.Active)
        {
            return;
        }

        Status = TenantStatus.Active;
    }

    public void Suspend() => Status = TenantStatus.Suspended;

    private static string ValidateName(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > NameMaxLength)
        {
            throw new DomainException($"Tenant name must be 1-{NameMaxLength} characters.");
        }

        return trimmed;
    }
}

public enum TenantStatus
{
    PendingActivation = 0,
    Active = 1,
    Suspended = 2,
}
