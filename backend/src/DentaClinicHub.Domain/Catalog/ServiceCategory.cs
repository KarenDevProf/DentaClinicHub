using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Catalog;

/// <summary>
/// A group of services. Every clinic starts with the ten standard categories of spec section 07 (Code set, the UI
/// translates it); a clinic may add its own (Name set). Archived instead of deleted.
/// </summary>
public sealed class ServiceCategory : Entity, ITenantOwned, IAuditable
{
    public static IReadOnlyList<string> StandardCodes { get; } =
    [
        "Consultation", "Diagnostics", "Therapy", "Endodontics", "Surgery",
        "Implantology", "Orthodontics", "Prosthodontics", "Pediatric", "HygieneAesthetics",
    ];

    private ServiceCategory()
    {
    }

    private ServiceCategory(Guid tenantId, string? code, string? name, int sortOrder)
    {
        TenantId = tenantId;
        Code = code;
        Name = name;
        SortOrder = sortOrder;
    }

    public Guid TenantId { get; private set; }

    /// <summary>Standard category code, or null for the clinic's own category.</summary>
    public string? Code { get; private set; }

    /// <summary>Name of the clinic's own category; null for standard ones.</summary>
    public string? Name { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsArchived { get; private set; }

    public static IEnumerable<ServiceCategory> CreateStandard(Guid tenantId) =>
        StandardCodes.Select((code, i) => new ServiceCategory(tenantId, code, null, i));

    public static ServiceCategory CreateCustom(Guid tenantId, string name, int sortOrder) =>
        new(tenantId, null, FieldRules.Required("name", name, FieldRules.ResourceNameMaxLength), sortOrder);

    /// <summary>Only the clinic's own categories have a name to change.</summary>
    public void Rename(string name)
    {
        if (Code is not null)
        {
            throw new DomainValidationException("name", ValidationCodes.Invalid, "A standard category cannot be renamed.");
        }

        Name = FieldRules.Required("name", name, FieldRules.ResourceNameMaxLength);
    }

    public void Archive() => IsArchived = true;

    public void Restore() => IsArchived = false;
}
