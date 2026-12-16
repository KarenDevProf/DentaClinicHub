using System.Text.RegularExpressions;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Patients;

/// <summary>
/// Administrative patient card of one clinic (spec section 08). Medical history, treatment and money live elsewhere
/// behind their own permissions. Phone and email are not unique: a family may share one contact.
/// </summary>
public sealed partial class Patient : Entity, ITenantOwned, IAuditable
{
    public const int NameMaxLength = 100;
    public const int NoteMaxLength = 500;
    public const int EmergencyContactMaxLength = 200;

    private Patient()
    {
        FirstName = LastName = SearchKey = string.Empty;
    }

    public Patient(Guid tenantId, int patientNumber, PatientDetails details, DateOnly today, DateTimeOffset nowUtc)
    {
        if (tenantId == Guid.Empty)
        {
            throw new DomainException("Tenant is required.");
        }

        if (patientNumber <= 0)
        {
            throw new DomainException("Patient number must be positive.");
        }

        TenantId = tenantId;
        PatientNumber = patientNumber;
        FirstName = LastName = SearchKey = string.Empty;
        CreatedAtUtc = nowUtc;
        Update(details, today, nowUtc);
    }

    public Guid TenantId { get; private set; }

    /// <summary>Card number, sequential within the clinic, never reused.</summary>
    public int PatientNumber { get; private set; }

    public string FirstName { get; private set; }

    public string LastName { get; private set; }

    public string? MiddleName { get; private set; }

    public DateOnly? DateOfBirth { get; private set; }

    /// <summary>Optional (spec 08: only when there is a reason to keep it).</summary>
    public Gender? Gender { get; private set; }

    /// <summary>E.164, Armenian numbers without a country code get +374.</summary>
    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? Address { get; private set; }

    public string PreferredLanguage { get; private set; } = "hy-AM";

    public string? EmergencyContact { get; private set; }

    /// <summary>How the patient found the clinic.</summary>
    public PatientSource? Source { get; private set; }

    /// <summary>
    /// ՀԾՀ (public services number, v2.1 §2.1), encrypted by the application; null when not given.
    /// Read and changed only through the service that holds the key and checks the separate permission.
    /// </summary>
    public string? PublicServicesNumberEncrypted { get; private set; }

    public bool IsArchived { get; private set; }

    /// <summary>Transliterated name for search in hy/lat/cyr (<see cref="NameSearch"/>).</summary>
    public string SearchKey { get; private set; }

    /// <summary>Digits of the phone, for search by part of the number.</summary>
    public string? PhoneDigits { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public string FullName => MiddleName is null ? $"{LastName} {FirstName}" : $"{LastName} {FirstName} {MiddleName}";

    public void Update(PatientDetails details, DateOnly today, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (!Tenant.SupportedLocales.Contains(details.PreferredLanguage))
        {
            throw new DomainValidationException("preferredLanguage", ValidationCodes.Invalid, "Unsupported language.");
        }

        if (details.DateOfBirth is { } dob && (dob > today || dob.Year < 1900))
        {
            throw new DomainValidationException("dateOfBirth", ValidationCodes.Invalid, "Date of birth is not plausible.");
        }

        FirstName = FieldRules.Required("firstName", details.FirstName, NameMaxLength);
        LastName = FieldRules.Required("lastName", details.LastName, NameMaxLength);
        MiddleName = FieldRules.Optional("middleName", details.MiddleName, NameMaxLength);
        DateOfBirth = details.DateOfBirth;
        Gender = details.Gender;
        Phone = NormalizePhone("phone", details.Phone);
        Email = FieldRules.Email("email", details.Email);
        Address = FieldRules.Optional("address", details.Address, FieldRules.AddressMaxLength);
        PreferredLanguage = details.PreferredLanguage;
        EmergencyContact = FieldRules.Optional("emergencyContact", details.EmergencyContact, EmergencyContactMaxLength);
        Source = details.Source;
        SearchKey = NameSearch.Key($"{LastName} {FirstName} {MiddleName}");
        PhoneDigits = Phone is null ? null : NameSearch.Digits(Phone);
        UpdatedAtUtc = nowUtc;
    }

    public void SetPublicServicesNumberEncrypted(string? encrypted, DateTimeOffset nowUtc)
    {
        PublicServicesNumberEncrypted = encrypted;
        UpdatedAtUtc = nowUtc;
    }

    public const int AdultAge = 18;

    /// <summary>Under 18 on the given date; false when the birth date is unknown.</summary>
    public bool IsMinorOn(DateOnly date) => DateOfBirth is { } dob && dob.AddYears(AdultAge) > date;

    public void Archive() => IsArchived = true;

    public void Restore() => IsArchived = false;

    /// <summary>ՀԾՀ is 10 digits; spaces are ignored. Returns null for empty input.</summary>
    public static string? ValidatePublicServicesNumber(string? value)
    {
        var digits = value is null ? null : new string([.. value.Where(c => !char.IsWhiteSpace(c))]);
        if (string.IsNullOrEmpty(digits))
        {
            return null;
        }

        return PublicServicesNumberPattern().IsMatch(digits)
            ? digits
            : throw new DomainValidationException("publicServicesNumber", ValidationCodes.Invalid, "ՀԾՀ must be 10 digits.");
    }

    /// <summary>
    /// To E.164: spaces, dashes and brackets are dropped; 00 becomes +; a local Armenian number (0XX XXXXXX or
    /// 8 digits) gets +374.
    /// </summary>
    public static string? NormalizePhone(string field, string? value)
    {
        var raw = FieldRules.Optional(field, value, FieldRules.PhoneMaxLength);
        if (raw is null)
        {
            return null;
        }

        var plus = raw.StartsWith('+');
        var digits = NameSearch.Digits(raw);
        if (raw.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '(' or ')' or '+')))
        {
            throw new DomainValidationException(field, ValidationCodes.Invalid, "Phone has an invalid format.");
        }

        string e164;
        if (plus)
        {
            e164 = "+" + digits;
        }
        else if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            e164 = "+" + digits[2..];
        }
        else if (digits.Length == 9 && digits[0] == '0')
        {
            e164 = "+374" + digits[1..];
        }
        else if (digits.Length == 8)
        {
            e164 = "+374" + digits;
        }
        else if (digits.StartsWith("374", StringComparison.Ordinal) && digits.Length == 11)
        {
            e164 = "+" + digits;
        }
        else
        {
            throw new DomainValidationException(field, ValidationCodes.Invalid, "Phone has an invalid format.");
        }

        return E164Pattern().IsMatch(e164)
            ? e164
            : throw new DomainValidationException(field, ValidationCodes.Invalid, "Phone has an invalid format.");
    }

    [GeneratedRegex(@"^[0-9]{10}$")]
    private static partial Regex PublicServicesNumberPattern();

    [GeneratedRegex(@"^\+[1-9][0-9]{7,14}$")]
    private static partial Regex E164Pattern();
}

public sealed record PatientDetails(
    string FirstName,
    string LastName,
    string? MiddleName,
    DateOnly? DateOfBirth,
    Gender? Gender,
    string? Phone,
    string? Email,
    string? Address,
    string PreferredLanguage,
    string? EmergencyContact,
    PatientSource? Source);

public enum Gender
{
    Female = 1,
    Male = 2,
}

/// <summary>Where the patient came from (spec 08: "источник привлечения").</summary>
public enum PatientSource
{
    Referral = 1,
    Internet = 2,
    SocialMedia = 3,
    Advertising = 4,
    WalkIn = 5,
    Marketplace = 6,
    Other = 7,
}
