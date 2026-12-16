using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Patients;

/// <summary>
/// A consent the clinic received (v2.1 §2.3, spec 15): which document and version, when, how, and who signed —
/// the patient, or a representative with confirmed authority for a minor. Never edited or deleted; a withdrawal
/// is recorded as a revocation, and a new version means a new consent.
/// </summary>
public sealed class PatientConsent : Entity, ITenantOwned, IAuditable
{
    private PatientConsent()
    {
        TemplateVersion = string.Empty;
    }

    public PatientConsent(
        Guid tenantId, Guid patientId, ConsentTemplate template, ConsentMethod method, Guid? guardianId, Guid? userId, DateTimeOffset givenAtUtc)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (!Enum.IsDefined(method))
        {
            throw new DomainValidationException("method", ValidationCodes.Invalid, "Unknown consent method.");
        }

        TenantId = tenantId;
        PatientId = patientId;
        Kind = template.Kind;
        TemplateVersion = template.Version;
        Method = method;
        GuardianId = guardianId;
        RecordedByUserId = userId;
        GivenAtUtc = givenAtUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    public ConsentKind Kind { get; private set; }

    /// <summary>Version of the document text the person saw (<see cref="ConsentTemplates"/>).</summary>
    public string TemplateVersion { get; private set; }

    public ConsentMethod Method { get; private set; }

    /// <summary>Set when a representative signed for a minor; null when the patient signed.</summary>
    public Guid? GuardianId { get; private set; }

    public Guid? RecordedByUserId { get; private set; }

    public DateTimeOffset GivenAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public Guid? RevokedByUserId { get; private set; }

    public bool IsActive => RevokedAtUtc is null;

    public void Revoke(Guid? userId, DateTimeOffset nowUtc)
    {
        if (RevokedAtUtc is not null)
        {
            throw new DomainValidationException("consent", ValidationCodes.Archived, "The consent is already revoked.");
        }

        RevokedAtUtc = nowUtc;
        RevokedByUserId = userId;
    }
}

public enum ConsentKind
{
    /// <summary>Processing of personal and health data (Law of RA on Personal Data Protection).</summary>
    PersonalData = 1,
}

/// <summary>How the consent was given. Electronic signatures need a legal check first (spec 15).</summary>
public enum ConsentMethod
{
    /// <summary>Signed on paper in the clinic; the paper stays in the clinic.</summary>
    Paper = 1,
}
