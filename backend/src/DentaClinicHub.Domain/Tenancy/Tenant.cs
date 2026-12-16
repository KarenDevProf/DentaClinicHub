using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Tenancy;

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

    /// <summary>Supported interface and document languages (v2.1 §2.7).</summary>
    public static IReadOnlyList<string> SupportedLocales { get; } = ["hy-AM", "ru-RU", "en-US"];

    // Legal and contact details of the clinic (spec section 07). Optional until the owner fills them in.
    public string? LegalName { get; private set; }

    /// <summary>Taxpayer number (ՀՎՀՀ), printed on invoices and needed for fiscal receipts.</summary>
    public string? TaxNumber { get; private set; }

    public string? RegistrationNumber { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? Website { get; private set; }

    public string? Address { get; private set; }

    public string? City { get; private set; }

    public void Rename(string name) => Name = ValidateName(name);

    public void UpdateDetails(ClinicDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (!SupportedLocales.Contains(details.DefaultLocale))
        {
            throw new DomainValidationException("defaultLocale", ValidationCodes.Invalid, "Unsupported language.");
        }

        Name = FieldRules.Required("name", details.Name, NameMaxLength);
        LegalName = FieldRules.Optional("legalName", details.LegalName, NameMaxLength);
        TaxNumber = FieldRules.TaxNumber("taxNumber", details.TaxNumber);
        RegistrationNumber = FieldRules.Optional("registrationNumber", details.RegistrationNumber, FieldRules.RegistrationNumberMaxLength);
        Phone = FieldRules.Phone("phone", details.Phone);
        Email = FieldRules.Email("email", details.Email);
        Website = FieldRules.Website("website", details.Website);
        Address = FieldRules.Optional("address", details.Address, FieldRules.AddressMaxLength);
        City = FieldRules.Optional("city", details.City, FieldRules.CityMaxLength);
        DefaultLocale = details.DefaultLocale;
    }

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

public sealed record ClinicDetails(
    string Name,
    string? LegalName,
    string? TaxNumber,
    string? RegistrationNumber,
    string? Phone,
    string? Email,
    string? Website,
    string? Address,
    string? City,
    string DefaultLocale);

public enum TenantStatus
{
    PendingActivation = 0,
    Active = 1,
    Suspended = 2,
}
