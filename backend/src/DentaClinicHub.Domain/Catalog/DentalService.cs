using System.Text.RegularExpressions;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Catalog;

/// <summary>
/// A service of the clinic's catalog (Service in spec section 07). Prices are separate rows (<see cref="ServicePrice"/>)
/// so their history is kept; invoices will copy name, codes and price as a snapshot (phase 5).
/// </summary>
public sealed partial class DentalService : Entity, ITenantOwned, IAuditable
{
    public const int DescriptionMaxLength = 1000;
    public const int CodeMaxLength = 50;
    public const int MinDuration = 5;
    public const int MaxDuration = 480;

    private readonly List<ServiceDoctor> _doctors = [];

    private DentalService()
    {
        Name = string.Empty;
    }

    public DentalService(Guid tenantId, ServiceDetails details)
    {
        TenantId = tenantId;
        Name = string.Empty;
        Update(details);
    }

    public Guid TenantId { get; private set; }

    public Guid CategoryId { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    /// <summary>Default length of an appointment for this service, minutes (multiple of 5).</summary>
    public int DurationMinutes { get; private set; }

    /// <summary>Classification code printed on itemized fiscal receipts from 2027 (v2.1 §2.1). Which classifier — open question for the accountant.</summary>
    public string? ClassificationCode { get; private set; }

    /// <summary>Service code of the e-health system (v2.1 §2.1, ArMed).</summary>
    public string? HealthServiceCode { get; private set; }

    public bool IsArchived { get; private set; }

    /// <summary>
    /// "Invite again after N months" (v2.1 §4, task 3.9): after a completed visit with this service the patient appears
    /// on the reception's recall list. Null: no recall.
    /// </summary>
    public int? RecallIntervalMonths { get; private set; }

    /// <summary>
    /// What the service leaves on the tooth (task 4.4): a done procedure with a tooth adds this condition to the dental
    /// chart, e.g. a filling or "missing" after an extraction. Null: the chart is not changed.
    /// </summary>
    public string? ChartCondition { get; private set; }

    public IReadOnlyCollection<ServiceDoctor> Doctors => _doctors;

    public void Update(ServiceDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        CategoryId = details.CategoryId;
        Name = FieldRules.Required("name", details.Name, FieldRules.NameMaxLength);
        Description = FieldRules.Optional("description", details.Description, DescriptionMaxLength);
        DurationMinutes = ValidateDuration("durationMinutes", details.DurationMinutes);
        ClassificationCode = ValidateCode("classificationCode", details.ClassificationCode);
        HealthServiceCode = ValidateCode("healthServiceCode", details.HealthServiceCode);
    }

    /// <summary>Replaces the doctors who provide the service, each with an optional own duration.</summary>
    public void SetDoctors(IReadOnlyCollection<(Guid MembershipId, int? DurationMinutes)> doctors)
    {
        ArgumentNullException.ThrowIfNull(doctors);
        if (doctors.Select(d => d.MembershipId).Distinct().Count() != doctors.Count)
        {
            throw new DomainValidationException("doctors", ValidationCodes.Duplicate, "A doctor is listed twice.");
        }

        _doctors.Clear();
        foreach (var (membershipId, duration) in doctors)
        {
            _doctors.Add(new ServiceDoctor(TenantId, Id, membershipId, duration is { } d ? ValidateDuration("doctors", d) : null));
        }
    }

    public void SetRecall(int? months) =>
        RecallIntervalMonths = months is { } m ? Patients.PatientRecall.ValidateInterval(m) : null;

    public void SetChartCondition(string? code) =>
        ChartCondition = string.IsNullOrWhiteSpace(code) ? null
            : Clinical.ToothConditionType.ProcedureEffects.Contains(code) ? code
            : throw new DomainValidationException("chartCondition", ValidationCodes.Invalid, "Not a condition a procedure leaves on a tooth.");

    public void Archive() => IsArchived = true;

    public void Restore() => IsArchived = false;

    public static int ValidateDuration(string field, int minutes) =>
        minutes is >= MinDuration and <= MaxDuration && minutes % 5 == 0
            ? minutes
            : throw new DomainValidationException(field, ValidationCodes.Invalid, $"Duration must be {MinDuration}–{MaxDuration} minutes in steps of 5.");

    private static string? ValidateCode(string field, string? value)
    {
        var code = FieldRules.Optional(field, value, CodeMaxLength);
        return code is null || CodePattern().IsMatch(code)
            ? code
            : throw new DomainValidationException(field, ValidationCodes.Invalid, "Use letters, digits, '.', '-' or '/'.");
    }

    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N}./-]*$")]
    private static partial Regex CodePattern();
}

public sealed record ServiceDetails(Guid CategoryId, string Name, string? Description, int DurationMinutes, string? ClassificationCode, string? HealthServiceCode);

/// <summary>A doctor who provides the service, optionally with their own duration (spec section 07).</summary>
public sealed class ServiceDoctor : ITenantOwned
{
    private ServiceDoctor()
    {
    }

    internal ServiceDoctor(Guid tenantId, Guid serviceId, Guid membershipId, int? durationMinutes)
    {
        TenantId = tenantId;
        ServiceId = serviceId;
        MembershipId = membershipId;
        DurationMinutes = durationMinutes;
    }

    public Guid TenantId { get; private set; }

    public Guid ServiceId { get; private set; }

    public Guid MembershipId { get; private set; }

    /// <summary>Null: the service's default duration.</summary>
    public int? DurationMinutes { get; private set; }
}
