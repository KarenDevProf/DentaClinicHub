namespace DentaClinicHub.Contracts.Clinical;

/// <summary>The four sections of a clinical note; every one is optional, but a final note is never empty.</summary>
public sealed record ClinicalNoteSections(string? Complaints, string? HistoryOfPresentIllness, string? Examination, string? Recommendations);

/// <param name="BasedOnVersion">The draft version the editor was opened with; a newer one gives 409 CONCURRENT_CHANGE.</param>
public sealed record SaveClinicalNoteDraftRequest(int BasedOnVersion, ClinicalNoteSections Sections);

/// <param name="BasedOnVersion">The draft version being finalized; a newer one gives 409 CONCURRENT_CHANGE.</param>
public sealed record FinalizeClinicalNoteRequest(int BasedOnVersion);

/// <param name="Reason">Why the final note is corrected; required and kept with the revision.</param>
public sealed record AmendClinicalNoteRequest(string Reason, ClinicalNoteSections Sections);

public sealed record ClinicalNoteRevisionDto(int Number, ClinicalNoteSections Sections, string? Reason, string? Author, DateTimeOffset CreatedAtUtc);

/// <param name="Status">Draft, Finalized or Amended.</param>
/// <param name="Sections">The draft while a draft, otherwise the latest revision.</param>
/// <param name="Revisions">Final revisions, newest first; empty while a draft.</param>
public sealed record ClinicalNoteResponse(
    string Status,
    int DraftVersion,
    ClinicalNoteSections Sections,
    DateTimeOffset? FinalizedAtUtc,
    string? FinalizedBy,
    IReadOnlyList<ClinicalNoteRevisionDto> Revisions);

/// <param name="Status">Open or Completed.</param>
public sealed record EncounterResponse(
    Guid Id,
    Guid AppointmentId,
    Guid PatientId,
    int PatientNumber,
    string PatientName,
    Guid DoctorId,
    string DoctorName,
    DateTimeOffset AppointmentStartAtUtc,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string Status,
    ClinicalNoteResponse Note);

/// <summary>A row of the patient's visit list: no clinical text.</summary>
public sealed record EncounterListItem(
    Guid Id,
    Guid AppointmentId,
    string DoctorName,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string Status,
    string NoteStatus);
