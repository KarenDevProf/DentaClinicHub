using DentClinicHub.SharedKernel;

namespace DentClinicHub.Domain.Clinical;

/// <summary>
/// A draft short list of dental ICD-10 codes (K00–K14) for the diagnosis picker (task 4.4), to be reviewed by a dentist.
/// A diagnosis can also be free text. Titles are translated by the UI.
/// </summary>
public static class DentalDiagnosisCodes
{
    public static IReadOnlyList<string> All { get; } =
    [
        "K00.6", "K01.1", "K02.0", "K02.1", "K02.2", "K02.3", "K03.0", "K03.1", "K03.6",
        "K04.0", "K04.1", "K04.4", "K04.5", "K04.7", "K05.0", "K05.1", "K05.3", "K07.3", "K08.1", "K12.0",
    ];
}

/// <summary>
/// A diagnosis made at a visit, optionally on a tooth (task 4.4): an ICD-10 code from the short list and/or free text.
/// Never edited: a wrong one is withdrawn with a reason and stays visible.
/// </summary>
public sealed class Diagnosis : Entity, ITenantOwned, IAuditable
{
    public const int TextMaxLength = 1000;
    public const int ReasonMaxLength = 500;

    private Diagnosis()
    {
        ProtectedContent = string.Empty;
    }

    public Diagnosis(Guid tenantId, Guid patientId, Guid encounterId, int? tooth, string protectedContent, Guid? userId, DateTimeOffset nowUtc)
    {
        if (tooth is { } t && !Fdi.IsValid(t))
        {
            throw new DomainValidationException("tooth", ValidationCodes.Invalid, "Not an FDI tooth number.");
        }

        ArgumentException.ThrowIfNullOrEmpty(protectedContent);
        TenantId = tenantId;
        PatientId = patientId;
        EncounterId = encounterId;
        Tooth = tooth;
        ProtectedContent = protectedContent;
        CreatedByUserId = userId;
        CreatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    public Guid EncounterId { get; private set; }

    public int? Tooth { get; private set; }

    /// <summary>Code and text as encrypted JSON (medical data, ADR 0023).</summary>
    public string ProtectedContent { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? WithdrawnAtUtc { get; private set; }

    public Guid? WithdrawnByUserId { get; private set; }

    public string? WithdrawnReason { get; private set; }

    public bool IsWithdrawn => WithdrawnAtUtc is not null;

    /// <summary>Checks a code from the list or free text; at least one is needed.</summary>
    public static (string? Code, string? Text) Validate(string? code, string? text)
    {
        var c = string.IsNullOrWhiteSpace(code) ? null : code.Trim();
        if (c is not null && !DentalDiagnosisCodes.All.Contains(c))
        {
            throw new DomainValidationException("code", ValidationCodes.Invalid, "Not a code of the list.");
        }

        var t = Clinics.FieldRules.Optional("text", text, TextMaxLength);
        return c is null && t is null
            ? throw new DomainValidationException("code", ValidationCodes.Required, "Choose a code or write the diagnosis.")
            : (c, t);
    }

    public void Withdraw(string? reason, Guid? userId, DateTimeOffset nowUtc)
    {
        if (IsWithdrawn)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "Already withdrawn.");
        }

        WithdrawnReason = Clinics.FieldRules.Required("reason", reason, ReasonMaxLength);
        WithdrawnByUserId = userId;
        WithdrawnAtUtc = nowUtc;
    }
}

/// <summary>
/// A procedure done at a visit (task 4.4): a service of the clinic's price list, optionally on a tooth and surfaces,
/// by the visit's doctor. Billing (phase 5) gets it through the outbox. Voided only while the visit is open.
/// </summary>
public sealed class Procedure : Entity, ITenantOwned, IAuditable
{
    public const int ReasonMaxLength = 500;

    private Procedure()
    {
        Surfaces = string.Empty;
    }

    public Procedure(Guid tenantId, Guid patientId, Guid encounterId, Guid serviceId, Guid doctorId, int? tooth, IReadOnlyCollection<string> surfaces,
        Guid? userId, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(surfaces);
        if (tooth is null && surfaces.Count > 0)
        {
            throw new DomainValidationException("surfaces", ValidationCodes.Invalid, "Surfaces need a tooth.");
        }

        if (tooth is { } t)
        {
            var allowed = Fdi.SurfacesOf(t);
            if (surfaces.Any(s => !allowed.Contains(s)))
            {
                throw new DomainValidationException("surfaces", ValidationCodes.Invalid, $"Tooth {t} has no such surface.");
            }

            surfaces = [.. allowed.Where(surfaces.Contains)];
        }

        TenantId = tenantId;
        PatientId = patientId;
        EncounterId = encounterId;
        ServiceId = serviceId;
        DoctorId = doctorId;
        Tooth = tooth;
        Surfaces = string.Join(',', surfaces);
        PerformedByUserId = userId;
        PerformedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    public Guid EncounterId { get; private set; }

    public Guid ServiceId { get; private set; }

    /// <summary>The visit's doctor (membership), for billing and commissions.</summary>
    public Guid DoctorId { get; private set; }

    public int? Tooth { get; private set; }

    /// <summary>Comma-separated, in the tooth's surface order; empty = the whole tooth or no tooth.</summary>
    public string Surfaces { get; private set; }

    public IReadOnlyList<string> SurfaceList => Surfaces.Length == 0 ? [] : Surfaces.Split(',');

    public Guid? PerformedByUserId { get; private set; }

    public DateTimeOffset PerformedAtUtc { get; private set; }

    public DateTimeOffset? VoidedAtUtc { get; private set; }

    public Guid? VoidedByUserId { get; private set; }

    public string? VoidReason { get; private set; }

    public bool IsVoided => VoidedAtUtc is not null;

    public void Void(string? reason, Guid? userId, DateTimeOffset nowUtc)
    {
        if (IsVoided)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "Already voided.");
        }

        VoidReason = Clinics.FieldRules.Required("reason", reason, ReasonMaxLength);
        VoidedByUserId = userId;
        VoidedAtUtc = nowUtc;
    }
}
