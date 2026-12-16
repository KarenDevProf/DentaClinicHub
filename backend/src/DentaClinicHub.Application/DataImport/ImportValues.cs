using System.Globalization;
using System.Text.RegularExpressions;
using DentaClinicHub.Domain.Patients;

namespace DentaClinicHub.Application.DataImport;

/// <summary>
/// Turns the cell texts of old spreadsheets into values. Each method returns false when the text cannot be read; an
/// empty cell is a successful "no value". The domain then validates the values as for a form.
/// </summary>
public static partial class ImportValues
{
    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy-M-d", "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "yyyy.MM.dd",
        "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm:ss",
    ];

    private static readonly Dictionary<string, Gender> Genders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["female"] = Gender.Female, ["f"] = Gender.Female, ["woman"] = Gender.Female,
        ["ж"] = Gender.Female, ["жен"] = Gender.Female, ["женский"] = Gender.Female, ["женщина"] = Gender.Female,
        ["կ"] = Gender.Female, ["կին"] = Gender.Female, ["իգական"] = Gender.Female,
        ["male"] = Gender.Male, ["m"] = Gender.Male, ["man"] = Gender.Male,
        ["м"] = Gender.Male, ["муж"] = Gender.Male, ["мужской"] = Gender.Male, ["мужчина"] = Gender.Male,
        ["ա"] = Gender.Male, ["տղամարդ"] = Gender.Male, ["արական"] = Gender.Male,
    };

    private static readonly Dictionary<string, string> Languages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hy"] = "hy-AM", ["hy-am"] = "hy-AM", ["arm"] = "hy-AM", ["հայերեն"] = "hy-AM", ["армянский"] = "hy-AM", ["armenian"] = "hy-AM",
        ["ru"] = "ru-RU", ["ru-ru"] = "ru-RU", ["rus"] = "ru-RU", ["ռուսերեն"] = "ru-RU", ["русский"] = "ru-RU", ["russian"] = "ru-RU",
        ["en"] = "en-US", ["en-us"] = "en-US", ["eng"] = "en-US", ["անգլերեն"] = "en-US", ["английский"] = "en-US", ["english"] = "en-US",
    };

    /// <summary>Dates as people type them, ISO, or an Excel serial number (a date cell saved without its format).</summary>
    public static bool TryDate(string? text, out DateOnly? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var trimmed = text.Trim();
        if (DateTime.TryParseExact(trimmed, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            value = DateOnly.FromDateTime(parsed);
            return true;
        }

        // Excel counts days from 1899-12-30; 1 to 2958465 is 1900-01-01 to 9999-12-31.
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial)
            && serial is >= 1 and < 2958466 && serial == Math.Floor(serial))
        {
            value = new DateOnly(1899, 12, 30).AddDays((int)serial);
            return true;
        }

        return false;
    }

    /// <summary>
    /// A time of day: "9:30", "09:30", "09:30:00", a time cell read as a date-time, or Excel's day fraction (0.395833 =
    /// 09:30). Rounded to the minute.
    /// </summary>
    public static bool TryTime(string? text, out TimeOnly? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var trimmed = text.Trim();
        if (TimeOnly.TryParseExact(trimmed, ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss", "H.mm", "HH.mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            value = new TimeOnly(time.Hour, time.Minute);
            return true;
        }

        if (DateTime.TryParseExact(trimmed, ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime))
        {
            value = new TimeOnly(dateTime.Hour, dateTime.Minute);
            return true;
        }

        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var fraction) && fraction is > 0 and < 1)
        {
            var minutes = (int)Math.Round(fraction * 24 * 60);
            value = minutes < 24 * 60 ? new TimeOnly(minutes / 60, minutes % 60) : null;
            return value is not null;
        }

        return false;
    }

    public static bool TryGender(string? text, out Gender? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (Genders.TryGetValue(text.Trim().TrimEnd('.'), out var gender))
        {
            value = gender;
            return true;
        }

        return false;
    }

    /// <summary>hy/ru/en in any common spelling; empty means Armenian, as on the form.</summary>
    public static bool TryLanguage(string? text, out string value)
    {
        value = "hy-AM";
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (Languages.TryGetValue(text.Trim(), out var language))
        {
            value = language;
            return true;
        }

        return false;
    }

    /// <summary>A whole number; "30.0" (how a number cell is often saved) is accepted.</summary>
    public static bool TryWholeNumber(string? text, out int? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            && number == decimal.Truncate(number) && number is >= int.MinValue and <= int.MaxValue)
        {
            value = (int)number;
            return true;
        }

        return false;
    }

    /// <summary>
    /// A price in whole drams: "15000", "15 000", "15,000", "15.000", "15000.00", "15 000 ֏". Fractions of a dram and
    /// ambiguous forms such as "15,5" are refused rather than guessed.
    /// </summary>
    public static bool TryAmount(string? text, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var compact = CurrencyOrSpace().Replace(text.Trim(), string.Empty);

        // Groups of three digits are thousands ("15,000", "15.000"); checked before "15000.00".
        if (Grouped().IsMatch(compact))
        {
            value = decimal.Parse(compact.Replace(",", string.Empty, StringComparison.Ordinal).Replace(".", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture);
            return true;
        }

        if (PlainOrZeroFraction().Match(compact) is { Success: true } plain)
        {
            value = decimal.Parse(plain.Groups[1].Value, CultureInfo.InvariantCulture);
            return true;
        }

        return false;
    }

    [GeneratedRegex(@"\s|֏|(?i:amd)|(?i:դր\.?)|(?i:драм)|(?i:dram)")]
    private static partial Regex CurrencyOrSpace();

    [GeneratedRegex(@"^(\d{1,12})(?:[.,]0+)?$")]
    private static partial Regex PlainOrZeroFraction();

    [GeneratedRegex(@"^\d{1,3}(?:,\d{3})+$|^\d{1,3}(?:\.\d{3})+$")]
    private static partial Regex Grouped();
}
