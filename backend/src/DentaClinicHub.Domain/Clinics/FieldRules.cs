using System.Text.RegularExpressions;

namespace DentaClinicHub.Domain.Clinics;

/// <summary>Validation of contact and registration fields shared by the clinic and its branches.</summary>
public static partial class FieldRules
{
    public const int NameMaxLength = 200;
    public const int ResourceNameMaxLength = 100;
    public const int AddressMaxLength = 300;
    public const int CityMaxLength = 100;
    public const int PhoneMaxLength = 30;
    public const int EmailMaxLength = 254;
    public const int WebsiteMaxLength = 300;
    public const int RegistrationNumberMaxLength = 50;

    public static string Required(string field, string? value, int maxLength) =>
        Optional(field, value, maxLength) ?? throw new DomainValidationException(field, ValidationCodes.Required, $"{field} is required.");

    /// <summary>Trims; empty becomes null.</summary>
    public static string? Optional(string field, string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > maxLength
            ? throw new DomainValidationException(field, ValidationCodes.TooLong, $"{field} must be at most {maxLength} characters.")
            : trimmed;
    }

    public static string? Phone(string field, string? value) =>
        Matches(field, Optional(field, value, PhoneMaxLength), PhonePattern());

    public static string? Email(string field, string? value) =>
        Matches(field, Optional(field, value, EmailMaxLength), EmailPattern());

    /// <summary>Armenian taxpayer number (ՀՎՀՀ): 8 digits.</summary>
    public static string? TaxNumber(string field, string? value) =>
        Matches(field, Optional(field, value, 8), TaxNumberPattern());

    public static string? Website(string field, string? value)
    {
        var url = Optional(field, value, WebsiteMaxLength);
        if (url is null)
        {
            return null;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? url
            : throw new DomainValidationException(field, ValidationCodes.Invalid, $"{field} must be an http(s) URL.");
    }

    public static string TimeZone(string field, string? value)
    {
        var id = Required(field, value, 64);
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out _)
            ? id
            : throw new DomainValidationException(field, ValidationCodes.Invalid, $"Unknown time zone {id}.");
    }

    private static string? Matches(string field, string? value, Regex pattern) =>
        value is null || pattern.IsMatch(value)
            ? value
            : throw new DomainValidationException(field, ValidationCodes.Invalid, $"{field} has an invalid format.");

    [GeneratedRegex(@"^\+?[0-9][0-9 ()\-]{5,28}$")]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^[0-9]{8}$")]
    private static partial Regex TaxNumberPattern();
}
