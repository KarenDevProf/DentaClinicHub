using System.Globalization;
using System.Text;
using DentaClinicHub.Domain.DataImport;

namespace DentaClinicHub.Application.DataImport;

/// <summary>
/// The fields an import file can fill, with the header names they are recognized by (hy/ru/en, the template's own
/// labels included). Headers are compared without case, spaces, punctuation and the "*" of required fields.
/// </summary>
public sealed record ImportField(string Key, bool Required, string Hy, string Ru, string En, params string[] Aliases)
{
    public string Label(string language) => language switch
    {
        "ru" => Ru,
        "en" => En,
        _ => Hy,
    };

    public IEnumerable<string> Names() => [Key, Hy, Ru, En, .. Aliases];
}

public static class ImportFields
{
    public static IReadOnlyList<ImportField> Patients { get; } =
    [
        new("lastName", true, "Ազգանուն", "Фамилия", "Last name", "surname", "family name"),
        new("firstName", true, "Անուն", "Имя", "First name", "name", "given name"),
        new("middleName", false, "Հայրանուն", "Отчество", "Middle name", "patronymic"),
        new("dateOfBirth", false, "Ծննդյան ամսաթիվ", "Дата рождения", "Date of birth", "birth date", "birthday", "dob", "ծննդյան օր", "др"),
        new("gender", false, "Սեռ", "Пол", "Gender", "sex"),
        new("phone", false, "Հեռախոս", "Телефон", "Phone", "mobile", "tel", "հեռ", "моб", "мобильный"),
        new("email", false, "Էլ. փոստ", "Эл. почта", "Email", "e-mail", "mail", "почта"),
        new("address", false, "Հասցե", "Адрес", "Address"),
        new("preferredLanguage", false, "Լեզու", "Язык", "Language"),
        new("emergencyContact", false, "Արտակարգ կոնտակտ", "Экстренный контакт", "Emergency contact"),
    ];

    public static IReadOnlyList<ImportField> Services { get; } =
    [
        new("category", true, "Կատեգորիա", "Категория", "Category", "group", "группа", "раздел"),
        new("name", true, "Ծառայություն", "Услуга", "Service", "name", "название", "անվանում"),
        new("durationMinutes", true, "Տևողություն (րոպե)", "Длительность (мин)", "Duration (min)", "duration", "длительность", "տևողություն", "minutes", "минуты"),
        new("price", false, "Գին (֏)", "Цена (֏)", "Price (AMD)", "price", "цена", "գին", "стоимость"),
        new("classificationCode", false, "Դասակարգման կոդ", "Код классификатора", "Classification code"),
        new("healthServiceCode", false, "ArMed կոդ", "Код ArMed", "ArMed code", "armed"),
        new("recallIntervalMonths", false, "Կրկնակի այց (ամիս)", "Повторный визит (мес)", "Recall (months)", "recall"),
    ];

    /// <summary>Future appointments (task 3.11). The patient is found by card number or, failing that, by phone.</summary>
    public static IReadOnlyList<ImportField> Appointments { get; } =
    [
        new("date", true, "Ամսաթիվ", "Дата", "Date", "день", "day"),
        new("time", true, "Ժամ", "Время", "Time", "начало", "start", "սկիզբ"),
        new("durationMinutes", false, "Տևողություն (րոպե)", "Длительность (мин)", "Duration (min)", "duration", "длительность", "տևողություն", "minutes", "минуты"),
        new("doctor", true, "Բժիշկ", "Врач", "Doctor", "доктор", "dentist"),
        new("chair", false, "Բազկաթոռ", "Кресло", "Chair"),
        new("branch", false, "Մասնաճյուղ", "Филиал", "Branch"),
        new("patientNumber", false, "Քարտի համար", "Номер карты", "Card number", "карта", "card", "patient number", "№"),
        new("phone", false, "Հեռախոս", "Телефон", "Phone", "mobile", "tel", "моб", "мобильный"),
        new("patientName", false, "Պացիենտ", "Пациент", "Patient", "фио", "name", "անուն"),
        new("service", false, "Ծառայություն", "Услуга", "Service", "процедура"),
        new("reason", false, "Այցի պատճառ", "Причина визита", "Reason", "причина", "comment", "комментарий"),
    ];

    public static IReadOnlyList<ImportField> For(ImportKind kind) => kind switch
    {
        ImportKind.Patients => Patients,
        ImportKind.Services => Services,
        _ => Appointments,
    };

    /// <summary>Template header: the label, with "*" for required fields.</summary>
    public static IReadOnlyList<string> TemplateHeaders(ImportKind kind, string language) =>
        [.. For(kind).Select(f => f.Required ? f.Label(language) + " *" : f.Label(language))];

    /// <summary>Maps every field to the first column whose header it recognizes; each column is used once.</summary>
    public static Dictionary<string, int> AutoMap(ImportKind kind, IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var normalized = headers.Select(Normalize).ToList();
        var mapping = new Dictionary<string, int>();
        var used = new HashSet<int>();

        foreach (var field in For(kind))
        {
            var names = field.Names().Select(Normalize).ToHashSet();
            for (var i = 0; i < normalized.Count; i++)
            {
                if (!used.Contains(i) && normalized[i].Length > 0 && names.Contains(normalized[i]))
                {
                    mapping[field.Key] = i;
                    used.Add(i);
                    break;
                }
            }
        }

        return mapping;
    }

    /// <summary>Lower case letters and digits only.</summary>
    public static string Normalize(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(header.Length);
        foreach (var c in header.ToLower(CultureInfo.InvariantCulture))
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}
