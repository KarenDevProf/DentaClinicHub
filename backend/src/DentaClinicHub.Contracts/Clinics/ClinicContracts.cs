namespace DentaClinicHub.Contracts.Clinics;

/// <summary>Clinic legal and contact details (spec section 07). TaxNumber is the Armenian ՀՎՀՀ (8 digits).</summary>
public sealed record ClinicResponse(
    Guid Id,
    string Name,
    string? LegalName,
    string? TaxNumber,
    string? RegistrationNumber,
    string? Phone,
    string? Email,
    string? Website,
    string? Address,
    string? City,
    string DefaultLocale,
    string TimeZoneId,
    string Currency);

public sealed record UpdateClinicRequest(
    string Name,
    string? LegalName,
    string? TaxNumber,
    string? RegistrationNumber,
    string? Phone,
    string? Email,
    string? Website,
    string? Address,
    string? City,
    string DefaultLocale);

/// <summary>An open period on a weekday in the branch's local time, [start, end). Day: ISO 8601, 1 = Monday … 7 = Sunday.</summary>
public sealed record OpeningIntervalDto(int Day, TimeOnly Start, TimeOnly End);

public sealed record BranchResponse(
    Guid Id,
    string Name,
    string? Address,
    string? City,
    string? Phone,
    string TimeZoneId,
    bool IsArchived,
    IReadOnlyList<OpeningIntervalDto> OpeningHours);

public sealed record SaveBranchRequest(
    string Name,
    string? Address,
    string? City,
    string? Phone,
    string? TimeZoneId,
    IReadOnlyList<OpeningIntervalDto>? OpeningHours);

/// <summary>A non-working day. BranchId null = the whole clinic.</summary>
public sealed record ClosureDayResponse(Guid Id, Guid? BranchId, DateOnly Date, string Name);

public sealed record CreateClosureDayRequest(Guid? BranchId, DateOnly Date, string Name);
