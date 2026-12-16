namespace DentaClinicHub.Contracts.Patients;

/// <param name="DisplayName">The representative's card name, or the name entered without a card.</param>
/// <param name="Relationship">Mother, Father, LegalGuardian, Grandparent or Other.</param>
public sealed record GuardianResponse(
    Guid Id,
    Guid? GuardianPatientId,
    int? GuardianPatientNumber,
    string DisplayName,
    string? Phone,
    string Relationship,
    string? AuthorityDocument,
    DateTimeOffset? AuthorityConfirmedAtUtc,
    bool IsAuthorityConfirmed);

/// <summary>Exactly one of <paramref name="GuardianPatientId"/> (a card of this clinic) or <paramref name="Name"/>.</summary>
public sealed record SaveGuardianRequest(Guid? GuardianPatientId, string? Name, string? Phone, string Relationship);

/// <param name="Document">What was checked, e.g. "birth certificate".</param>
public sealed record ConfirmGuardianAuthorityRequest(string Document);

/// <param name="Text">Document text by UI language (hy, ru, en).</param>
/// <param name="IsDraft">Not yet approved by a lawyer.</param>
public sealed record ConsentTemplateResponse(string Kind, string Version, bool IsDraft, IReadOnlyDictionary<string, string> Text);

/// <param name="IsCurrentVersion">Signed on the current template version; otherwise a new consent may be needed.</param>
/// <param name="SignedBy">Name of the representative, or null when the patient signed.</param>
public sealed record ConsentResponse(
    Guid Id,
    string Kind,
    string TemplateVersion,
    bool IsCurrentVersion,
    string Method,
    Guid? GuardianId,
    string? SignedBy,
    string? RecordedBy,
    DateTimeOffset GivenAtUtc,
    DateTimeOffset? RevokedAtUtc,
    string? RevokedBy,
    bool IsActive);

/// <param name="Kind">PersonalData.</param>
/// <param name="Method">Paper.</param>
/// <param name="GuardianId">Required for a minor: a representative with confirmed authority.</param>
public sealed record RecordConsentRequest(string Kind, string Method, Guid? GuardianId);

/// <param name="CanEdit">The caller wrote it (only the author edits).</param>
/// <param name="CanRemove">The author or someone with Patients.Archive.</param>
public sealed record NoteResponse(Guid Id, string Text, string? Author, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, bool CanEdit, bool CanRemove);

public sealed record SaveNoteRequest(string Text);

/// <param name="Subject">Patient, PatientGuardian, PatientConsent or PatientNote.</param>
/// <param name="Action">Created, Updated or Deleted.</param>
/// <param name="ChangedFields">Names of changed fields only, never values.</param>
public sealed record PatientActivityResponse(DateTimeOffset OccurredAtUtc, string Subject, string Action, IReadOnlyList<string> ChangedFields, string? User);
