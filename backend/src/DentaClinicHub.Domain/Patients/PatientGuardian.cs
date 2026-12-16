using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Patients;

/// <summary>
/// Representative of a minor patient (spec 08: "связь с представителями несовершеннолетних проверяется").
/// Either another patient card of the clinic (a parent who is also a patient) or just a name and phone.
/// Authority is confirmed by the clinic against a document (birth certificate, court decision) before the
/// representative signs consents on the child's behalf. Family ties give no access to an adult's data (spec 05).
/// </summary>
public sealed class PatientGuardian : Entity, ITenantOwned, IAuditable
{
    public const int MaxPerPatient = 4;
    public const int DocumentMaxLength = 200;

    private PatientGuardian()
    {
    }

    public PatientGuardian(Guid tenantId, Guid patientId, GuardianDetails details, DateTimeOffset nowUtc)
    {
        TenantId = tenantId;
        PatientId = patientId;
        CreatedAtUtc = nowUtc;
        Update(details);
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>The representative's own card in this clinic, if they have one.</summary>
    public Guid? GuardianPatientId { get; private set; }

    /// <summary>Name when the representative has no card.</summary>
    public string? Name { get; private set; }

    public string? Phone { get; private set; }

    public GuardianRelationship Relationship { get; private set; }

    /// <summary>What the clinic checked, e.g. "birth certificate"; set together with the confirmation time.</summary>
    public string? AuthorityDocument { get; private set; }

    public DateTimeOffset? AuthorityConfirmedAtUtc { get; private set; }

    public Guid? AuthorityConfirmedByUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public bool IsAuthorityConfirmed => AuthorityConfirmedAtUtc is not null;

    public void Update(GuardianDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var name = FieldRules.Optional("name", details.Name, Patient.NameMaxLength * 2);
        if ((details.GuardianPatientId is null) == (name is null))
        {
            throw new DomainValidationException("guardianPatientId", ValidationCodes.Required, "Choose a patient card or enter a name.");
        }

        if (details.GuardianPatientId == PatientId && PatientId != Guid.Empty)
        {
            throw new DomainValidationException("guardianPatientId", ValidationCodes.Self, "A patient cannot represent themselves.");
        }

        if (!Enum.IsDefined(details.Relationship))
        {
            throw new DomainValidationException("relationship", ValidationCodes.Invalid, "Unknown relationship.");
        }

        GuardianPatientId = details.GuardianPatientId;
        Name = name;
        Phone = Patient.NormalizePhone("phone", details.Phone);
        Relationship = details.Relationship;
    }

    public void ConfirmAuthority(string? document, Guid? userId, DateTimeOffset nowUtc)
    {
        AuthorityDocument = FieldRules.Required("authorityDocument", document, DocumentMaxLength);
        AuthorityConfirmedAtUtc = nowUtc;
        AuthorityConfirmedByUserId = userId;
    }
}

public sealed record GuardianDetails(Guid? GuardianPatientId, string? Name, string? Phone, GuardianRelationship Relationship);

public enum GuardianRelationship
{
    Mother = 1,
    Father = 2,
    LegalGuardian = 3,
    Grandparent = 4,
    Other = 5,
}
