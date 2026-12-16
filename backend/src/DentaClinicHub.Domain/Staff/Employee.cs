using System.Text.RegularExpressions;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Staff;

/// <summary>
/// Work profile of a clinic member (spec section 07: Employee, Doctor, EmployeeBranch). One per membership and keyed by it:
/// access (status, roles) lives on the membership, the profile holds what the clinic knows about the person.
/// Doctor fields (specializations, calendar colour) are used when the member has the Doctor role.
/// </summary>
public sealed partial class Employee : ITenantOwned, IAuditable
{
    public const int JobTitleMaxLength = 100;
    public const int MaxSpecializations = 10;

    private readonly List<EmployeeBranch> _branches = [];
    private List<string> _specializations = [];

    private Employee()
    {
    }

    public Employee(Guid tenantId, Guid membershipId)
    {
        if (tenantId == Guid.Empty || membershipId == Guid.Empty)
        {
            throw new DomainException("Tenant and membership are required.");
        }

        TenantId = tenantId;
        MembershipId = membershipId;
    }

    public Guid TenantId { get; private set; }

    public Guid MembershipId { get; private set; }

    /// <summary>Work phone in the clinic (the login email stays on the user).</summary>
    public string? Phone { get; private set; }

    public string? JobTitle { get; private set; }

    /// <summary>Colour of the doctor's appointments in the calendar, "#RRGGBB" (upper case).</summary>
    public string? CalendarColor { get; private set; }

    public IReadOnlyList<string> Specializations => _specializations;

    public IReadOnlyCollection<EmployeeBranch> Branches => _branches;

    /// <summary>Replaces the profile. Branch ids must already be checked to be active branches of this clinic.</summary>
    public void Update(string? phone, string? jobTitle, IReadOnlyCollection<Guid> branchIds, IReadOnlyCollection<string> specializations, string? calendarColor)
    {
        ArgumentNullException.ThrowIfNull(branchIds);
        ArgumentNullException.ThrowIfNull(specializations);

        Phone = FieldRules.Phone("phone", phone);
        JobTitle = FieldRules.Optional("jobTitle", jobTitle, JobTitleMaxLength);
        CalendarColor = ValidateColor(calendarColor);
        _specializations = ValidateSpecializations(specializations);

        var wanted = branchIds.ToHashSet();
        _branches.RemoveAll(b => !wanted.Contains(b.BranchId));
        foreach (var branchId in wanted.Where(id => !_branches.Exists(b => b.BranchId == id)))
        {
            _branches.Add(new EmployeeBranch(TenantId, MembershipId, branchId));
        }
    }

    private static string? ValidateColor(string? value)
    {
        var color = FieldRules.Optional("calendarColor", value, 7);
        return color is null || ColorPattern().IsMatch(color)
            ? color?.ToUpperInvariant()
            : throw new DomainValidationException("calendarColor", ValidationCodes.Invalid, "Calendar colour must be #RRGGBB.");
    }

    private static List<string> ValidateSpecializations(IReadOnlyCollection<string> codes)
    {
        var list = codes.Distinct(StringComparer.Ordinal).ToList();
        if (list.Count > MaxSpecializations || list.Exists(c => !Specialization.IsKnown(c)))
        {
            throw new DomainValidationException("specializations", ValidationCodes.Invalid, "Unknown specialization.");
        }

        // Catalog order keeps the stored list stable regardless of the order the client sent.
        return [.. Specialization.All.Where(list.Contains)];
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex ColorPattern();
}

/// <summary>A branch where the employee works (EmployeeBranch in spec section 07).</summary>
public sealed class EmployeeBranch : ITenantOwned
{
    private EmployeeBranch()
    {
    }

    internal EmployeeBranch(Guid tenantId, Guid membershipId, Guid branchId)
    {
        TenantId = tenantId;
        MembershipId = membershipId;
        BranchId = branchId;
    }

    public Guid TenantId { get; private set; }

    public Guid MembershipId { get; private set; }

    public Guid BranchId { get; private set; }
}
