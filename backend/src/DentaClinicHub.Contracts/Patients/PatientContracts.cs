namespace DentaClinicHub.Contracts.Patients;

/// <summary>Administrative patient card (spec section 08). ՀԾՀ is not here: it has its own endpoint and permission.</summary>
/// <param name="Gender">Female, Male or null.</param>
/// <param name="Source">Referral, Internet, SocialMedia, Advertising, WalkIn, Marketplace, Other or null.</param>
/// <param name="HasPublicServicesNumber">ՀԾՀ is recorded (the number itself needs Patients.ReadPublicServicesNumber).</param>
/// <param name="IsMinor">Under 18 today in the clinic's time zone: consents are signed by a representative.</param>
/// <param name="HasActiveDataConsent">A personal data consent is recorded and not revoked.</param>
public sealed record PatientResponse(
    Guid Id,
    int PatientNumber,
    string FirstName,
    string LastName,
    string? MiddleName,
    DateOnly? DateOfBirth,
    string? Gender,
    string? Phone,
    string? Email,
    string? Address,
    string PreferredLanguage,
    string? EmergencyContact,
    string? Source,
    bool HasPublicServicesNumber,
    bool IsMinor,
    bool HasActiveDataConsent,
    bool IsArchived,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

/// <param name="Phone">Any common format; stored as E.164, local Armenian numbers get +374.</param>
public sealed record SavePatientRequest(
    string FirstName,
    string LastName,
    string? MiddleName,
    DateOnly? DateOfBirth,
    string? Gender,
    string? Phone,
    string? Email,
    string? Address,
    string? PreferredLanguage,
    string? EmergencyContact,
    string? Source);

public sealed record PatientListItem(
    Guid Id,
    int PatientNumber,
    string FullName,
    DateOnly? DateOfBirth,
    string? Phone,
    bool IsArchived);

public sealed record PatientSearchResponse(IReadOnlyList<PatientListItem> Items, int Total, int Page, int PageSize);

/// <summary>Cards that may be the same person: same name (in any script) and birth date, or the same phone.</summary>
public sealed record PossibleDuplicatesResponse(IReadOnlyList<PatientListItem> Items);

/// <param name="PublicServicesNumber">ՀԾՀ, 10 digits; null when not recorded.</param>
public sealed record PublicServicesNumberResponse(string? PublicServicesNumber);

/// <param name="PublicServicesNumber">10 digits; null or empty removes it.</param>
public sealed record SetPublicServicesNumberRequest(string? PublicServicesNumber);
