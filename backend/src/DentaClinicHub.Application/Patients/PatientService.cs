using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Patients;

/// <summary>Patient cards: search, create, edit, archive, ՀԾՀ (task 3.1, spec section 08).</summary>
public sealed class PatientService(
    IAppDbContext db,
    ITenantContext tenantContext,
    ITenantCounters counters,
    IPatientDataProtector protector,
    TimeProvider clock)
{
    public const int MaxPageSize = 100;
    private const int MaxDuplicates = 10;

    /// <summary>
    /// Search by name in any script (transliterated key), by phone digits (3 or more) or by card number.
    /// Sorted by last name, then first name; archived cards only on request.
    /// </summary>
    public async Task<PatientSearchResponse> SearchAsync(string? search, bool includeArchived, int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var query = db.Patients.AsNoTracking();
        if (!includeArchived)
        {
            query = query.Where(p => !p.IsArchived);
        }

        var text = search?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            var key = NameSearch.Key(text);
            var digits = NameSearch.Digits(text);
            var isNumber = digits.Length == text.Length && int.TryParse(digits, out _);
            var number = isNumber ? int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture) : -1;
            var byPhone = digits.Length >= 3 ? digits : null;
            var byName = key.Length > 0 && !isNumber ? key : null;
            query = query.Where(p =>
                (byName != null && p.SearchKey.Contains(byName))
                || (byPhone != null && p.PhoneDigits != null && p.PhoneDigits.Contains(byPhone))
                || p.PatientNumber == number);
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .OrderBy(p => p.LastName).ThenBy(p => p.FirstName).ThenBy(p => p.PatientNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new PatientListItem(
                p.Id, p.PatientNumber, p.LastName + " " + p.FirstName + (p.MiddleName == null ? "" : " " + p.MiddleName),
                p.DateOfBirth, p.Phone, p.IsArchived))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PatientSearchResponse(items, total, page, pageSize);
    }

    public async Task<PatientResponse> GetAsync(Guid patientId, CancellationToken cancellationToken) =>
        await ResponseAsync(await LoadAsync(patientId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async Task<PatientResponse> CreateAsync(SavePatientRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");
        var (today, now) = await TodayAsync(cancellationToken).ConfigureAwait(false);
        var details = ToDetails(request);

        // Validate before taking a number, so that a typo does not leave a gap in card numbers.
        _ = new Patient(tenantId, 1, details, today, now);
        var number = await counters.NextAsync(tenantId, TenantCounter.PatientNumber, cancellationToken).ConfigureAwait(false);
        var patient = new Patient(tenantId, number, details, today, now);
        db.Patients.Add(patient);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(patient, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PatientResponse> UpdateAsync(Guid patientId, SavePatientRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var patient = await LoadAsync(patientId, cancellationToken).ConfigureAwait(false);
        EnsureNotArchived(patient);
        var (today, now) = await TodayAsync(cancellationToken).ConfigureAwait(false);
        patient.Update(ToDetails(request), today, now);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(patient, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PatientResponse> SetArchivedAsync(Guid patientId, bool archived, CancellationToken cancellationToken)
    {
        var patient = await LoadAsync(patientId, cancellationToken).ConfigureAwait(false);
        if (archived)
        {
            patient.Archive();
        }
        else
        {
            patient.Restore();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(patient, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Hints for the create form: same name key (any script) and the same birth date, or the same phone.
    /// Only hints: a family may share a phone, and the receptionist decides.
    /// </summary>
    public async Task<PossibleDuplicatesResponse> FindDuplicatesAsync(
        string? firstName, string? lastName, DateOnly? dateOfBirth, string? phone, Guid? exceptId, CancellationToken cancellationToken)
    {
        var first = NameSearch.Key(firstName);
        var last = NameSearch.Key(lastName);
        string? digits = null;
        try
        {
            digits = Patient.NormalizePhone("phone", phone) is { } e164 ? NameSearch.Digits(e164) : null;
        }
        catch (DomainValidationException)
        {
            // An unfinished phone in the form is not an error here.
        }

        var byName = first.Length > 0 && last.Length > 0 && dateOfBirth is not null;
        if (!byName && digits is null)
        {
            return new PossibleDuplicatesResponse([]);
        }

        var items = await db.Patients.AsNoTracking()
            .Where(p => p.Id != exceptId)
            .Where(p => (byName && p.DateOfBirth == dateOfBirth && p.SearchKey.Contains(last) && p.SearchKey.Contains(first))
                        || (digits != null && p.PhoneDigits == digits))
            .OrderBy(p => p.PatientNumber).Take(MaxDuplicates)
            .Select(p => new PatientListItem(
                p.Id, p.PatientNumber, p.LastName + " " + p.FirstName + (p.MiddleName == null ? "" : " " + p.MiddleName),
                p.DateOfBirth, p.Phone, p.IsArchived))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PossibleDuplicatesResponse(items);
    }

    /// <summary>Decrypts ՀԾՀ; the endpoint requires Patients.ReadPublicServicesNumber.</summary>
    public async Task<PublicServicesNumberResponse> GetPublicServicesNumberAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var patient = await LoadAsync(patientId, cancellationToken).ConfigureAwait(false);
        return new PublicServicesNumberResponse(
            patient.PublicServicesNumberEncrypted is { } value ? protector.Unprotect(value) : null);
    }

    public async Task<PublicServicesNumberResponse> SetPublicServicesNumberAsync(
        Guid patientId, SetPublicServicesNumberRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var patient = await LoadAsync(patientId, cancellationToken).ConfigureAwait(false);
        EnsureNotArchived(patient);
        var number = Patient.ValidatePublicServicesNumber(request.PublicServicesNumber);
        patient.SetPublicServicesNumberEncrypted(number is null ? null : protector.Protect(number), clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new PublicServicesNumberResponse(number);
    }

    private async Task<Patient> LoadAsync(Guid patientId, CancellationToken cancellationToken) =>
        await db.Patients.SingleOrDefaultAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private static void EnsureNotArchived(Patient patient)
    {
        if (patient.IsArchived)
        {
            throw new DomainValidationException("patient", ValidationCodes.Archived, "The card is archived; restore it first.");
        }
    }

    /// <summary>Today in the clinic's time zone (for the birth date check) and the current UTC time.</summary>
    internal async Task<(DateOnly Today, DateTimeOffset Now)> TodayAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        var zoneId = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.TimeZoneId).SingleAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        return (DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zoneId)).DateTime), now);
    }

    private static PatientDetails ToDetails(SavePatientRequest r) => new(
        r.FirstName,
        r.LastName,
        r.MiddleName,
        r.DateOfBirth,
        ParseEnum<Gender>("gender", r.Gender),
        r.Phone,
        r.Email,
        r.Address,
        string.IsNullOrWhiteSpace(r.PreferredLanguage) ? "hy-AM" : r.PreferredLanguage,
        r.EmergencyContact,
        ParseEnum<PatientSource>("source", r.Source));

    private static T? ParseEnum<T>(string field, string? value)
        where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Enum.TryParse<T>(value, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(value, out _)
            ? parsed
            : throw new DomainValidationException(field, ValidationCodes.Invalid, $"Unknown {field}.");
    }

    private async Task<PatientResponse> ResponseAsync(Patient p, CancellationToken cancellationToken)
    {
        var (today, _) = await TodayAsync(cancellationToken).ConfigureAwait(false);
        var hasConsent = await db.PatientConsents.AnyAsync(
            c => c.PatientId == p.Id && c.Kind == ConsentKind.PersonalData && c.RevokedAtUtc == null, cancellationToken).ConfigureAwait(false);
        return new PatientResponse(
            p.Id, p.PatientNumber, p.FirstName, p.LastName, p.MiddleName, p.DateOfBirth, p.Gender?.ToString(), p.Phone, p.Email,
            p.Address, p.PreferredLanguage, p.EmergencyContact, p.Source?.ToString(), p.PublicServicesNumberEncrypted is not null,
            p.IsMinorOn(today), hasConsent, p.IsArchived, p.CreatedAtUtc, p.UpdatedAtUtc);
    }
}
