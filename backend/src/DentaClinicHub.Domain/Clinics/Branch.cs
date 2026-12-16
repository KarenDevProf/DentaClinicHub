using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinics;

/// <summary>A location of the clinic (spec section 07). Branches are archived, not deleted: appointments will refer to them.</summary>
public sealed class Branch : Entity, ITenantOwned, IAuditable
{
    private List<OpeningInterval> _openingHours = [];

    private Branch()
    {
        Name = string.Empty;
        TimeZoneId = DefaultTimeZone;
    }

    public Branch(Guid tenantId, BranchDetails details, IEnumerable<OpeningInterval>? openingHours, DateTimeOffset nowUtc)
    {
        TenantId = tenantId;
        Name = string.Empty;
        TimeZoneId = DefaultTimeZone;
        CreatedAtUtc = nowUtc;
        Update(details, openingHours);
    }

    public const string DefaultTimeZone = "Asia/Yerevan";

    public Guid TenantId { get; private set; }

    public string Name { get; private set; }

    public string? Address { get; private set; }

    public string? City { get; private set; }

    public string? Phone { get; private set; }

    public string TimeZoneId { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public IReadOnlyList<OpeningInterval> OpeningHours => _openingHours;

    public void Update(BranchDetails details, IEnumerable<OpeningInterval>? openingHours)
    {
        ArgumentNullException.ThrowIfNull(details);
        Name = FieldRules.Required("name", details.Name, FieldRules.NameMaxLength);
        Address = FieldRules.Optional("address", details.Address, FieldRules.AddressMaxLength);
        City = FieldRules.Optional("city", details.City, FieldRules.CityMaxLength);
        Phone = FieldRules.Phone("phone", details.Phone);
        TimeZoneId = FieldRules.TimeZone("timeZoneId", details.TimeZoneId ?? DefaultTimeZone);
        _openingHours = [.. OpeningInterval.Normalize(openingHours)];
    }

    public void Archive() => IsArchived = true;

    public void Restore() => IsArchived = false;
}

public sealed record BranchDetails(string Name, string? Address, string? City, string? Phone, string? TimeZoneId);
