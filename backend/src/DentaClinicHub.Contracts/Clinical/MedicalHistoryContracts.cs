namespace DentaClinicHub.Contracts.Clinical;

/// <param name="BasedOnVersion">The version the form was opened with (0 when nothing was recorded); a newer saved
/// version gives 409 CONCURRENT_CHANGE instead of silently overwriting it.</param>
/// <param name="NoKnownAllergies">Asked and the patient has none; not the same as leaving allergies empty.</param>
/// <param name="Pregnancy">Unknown, No or Yes.</param>
public sealed record SaveMedicalHistoryRequest(
    int BasedOnVersion,
    string? Allergies,
    bool NoKnownAllergies,
    string? ChronicConditions,
    string? Medications,
    string? Contraindications,
    string Pregnancy,
    string? Notes);

/// <param name="Kind">allergy, contraindication or pregnancy.</param>
public sealed record MedicalAlertDto(string Kind, string? Text);

/// <summary>One version of the medical history; Version 0 means nothing was recorded yet.</summary>
public sealed record MedicalHistoryResponse(
    int Version,
    string? Allergies,
    bool NoKnownAllergies,
    string? ChronicConditions,
    string? Medications,
    string? Contraindications,
    string Pregnancy,
    string? Notes,
    IReadOnlyList<MedicalAlertDto> Alerts,
    DateTimeOffset? SavedAtUtc,
    string? SavedBy);

/// <summary>Only the warnings, for the calendar's visit card. Recorded is false when the history was never filled in.</summary>
public sealed record MedicalAlertsResponse(bool Recorded, IReadOnlyList<MedicalAlertDto> Alerts);
