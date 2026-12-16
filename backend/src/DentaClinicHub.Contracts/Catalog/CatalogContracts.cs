namespace DentaClinicHub.Contracts.Catalog;

/// <summary>Standard categories have Code (translated by the UI) and no Name; the clinic's own have Name and no Code.</summary>
public sealed record CategoryResponse(Guid Id, string? Code, string? Name, bool IsArchived);

public sealed record SaveCategoryRequest(string Name);

/// <param name="Price">Current clinic-wide price in AMD, null when not set.</param>
/// <param name="BranchPrices">Current price in each active branch: the branch's own or the clinic-wide one.</param>
/// <param name="RecallIntervalMonths">Invite the patient again this many months after a completed visit; null = no recall.</param>
/// <param name="ChartCondition">What a done procedure leaves on the tooth in the dental chart (filling, crown, implant, rootCanal, bridge, missing); null = nothing.</param>
public sealed record ServiceResponse(
    Guid Id,
    Guid CategoryId,
    string Name,
    string? Description,
    int DurationMinutes,
    string? ClassificationCode,
    string? HealthServiceCode,
    bool IsArchived,
    decimal? Price,
    IReadOnlyList<BranchPriceDto> BranchPrices,
    IReadOnlyList<ServiceDoctorDto> Doctors,
    int? RecallIntervalMonths,
    string? ChartCondition);

/// <param name="IsBranchPrice">The branch has its own price (otherwise the clinic-wide one applies).</param>
public sealed record BranchPriceDto(Guid BranchId, decimal? Amount, bool IsBranchPrice);

/// <param name="DurationMinutes">The doctor's own duration; null = the service's.</param>
public sealed record ServiceDoctorDto(Guid MembershipId, int? DurationMinutes);

/// <param name="Price">Only on create: the first clinic-wide price, in effect at once.</param>
/// <param name="RecallIntervalMonths">1–60: invite again after a completed visit (task 3.9); null = no recall.</param>
/// <param name="ChartCondition">filling, crown, implant, rootCanal, bridge or missing: added to the tooth when the procedure is done (task 4.4).</param>
public sealed record SaveServiceRequest(
    Guid CategoryId,
    string Name,
    string? Description,
    int DurationMinutes,
    string? ClassificationCode,
    string? HealthServiceCode,
    decimal? Price,
    int? RecallIntervalMonths = null,
    string? ChartCondition = null);

/// <param name="EffectiveFrom">Local date in the clinic's time zone when the price starts.</param>
/// <param name="IsFuture">Not in effect yet; only such a price can be deleted.</param>
public sealed record PriceResponse(Guid Id, Guid? BranchId, decimal Amount, string Currency, DateTimeOffset EffectiveFromUtc, DateOnly EffectiveFrom, bool IsFuture);

/// <param name="BranchId">Null: the clinic-wide price.</param>
/// <param name="EffectiveFrom">Null or today: in effect now. A later date: from the start of that day in the clinic's time zone.</param>
public sealed record SetPriceRequest(Guid? BranchId, decimal Amount, DateOnly? EffectiveFrom);

public sealed record SetServiceDoctorsRequest(IReadOnlyList<ServiceDoctorDto>? Doctors);
