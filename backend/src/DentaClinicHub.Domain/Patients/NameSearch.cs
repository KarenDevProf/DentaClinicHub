using System.Globalization;
using System.Text;

namespace DentaClinicHub.Domain.Patients;

/// <summary>
/// Search key for names typed in Armenian, Latin or Cyrillic (v2.1 §2.7). Every script is transliterated to Latin and
/// then reduced to a "skeleton": lower case, letters only, no h/y/j and no doubled letters. These are exactly the places
/// where the three spellings of one Armenian surname differ (Հովհաննիսյան, Hovhannisyan, Ованнисян → ovanisan), so the
/// same person is found whichever keyboard the receptionist uses. The key is for matching only and is never shown.
/// </summary>
public static class NameSearch
{
    private static readonly Dictionary<char, string> Armenian = new()
    {
        ['ա'] = "a", ['բ'] = "b", ['գ'] = "g", ['դ'] = "d", ['ե'] = "e", ['զ'] = "z", ['է'] = "e", ['ը'] = "e",
        ['թ'] = "t", ['ժ'] = "zh", ['ի'] = "i", ['լ'] = "l", ['խ'] = "kh", ['ծ'] = "ts", ['կ'] = "k", ['հ'] = "h",
        ['ձ'] = "dz", ['ղ'] = "gh", ['ճ'] = "ch", ['մ'] = "m", ['յ'] = "y", ['ն'] = "n", ['շ'] = "sh", ['ո'] = "o",
        ['չ'] = "ch", ['պ'] = "p", ['ջ'] = "j", ['ռ'] = "r", ['ս'] = "s", ['վ'] = "v", ['տ'] = "t", ['ր'] = "r",
        ['ց'] = "ts", ['ւ'] = "v", ['փ'] = "p", ['ք'] = "k", ['օ'] = "o", ['ֆ'] = "f", ['և'] = "ev",
    };

    private static readonly Dictionary<char, string> Cyrillic = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "e", ['ж'] = "zh",
        ['з'] = "z", ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o",
        ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts",
        ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "sh", ['ъ'] = "", ['ы'] = "i", ['ь'] = "", ['э'] = "e", ['ю'] = "yu",
        ['я'] = "ya",
    };

    /// <summary>The search key of a name or of a search query; empty when nothing searchable is left.</summary>
    public static string Key(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var lower = text.Trim().ToLower(CultureInfo.InvariantCulture);
        var latin = new StringBuilder(lower.Length + 8);
        for (var i = 0; i < lower.Length; i++)
        {
            var c = lower[i];
            var atWordStart = i == 0 || !char.IsLetter(lower[i - 1]);
            if (c == 'ո' && i + 1 < lower.Length && lower[i + 1] == 'ւ')
            {
                latin.Append('u'); // ու
                i++;
            }
            else if (c == 'ո' && atWordStart)
            {
                latin.Append("vo"); // Ոսկանյան = Voskanyan = Восканян
            }
            else if (c == 'ե' && atWordStart)
            {
                latin.Append("ye"); // Երեմյան = Yeremyan
            }
            else if (Armenian.TryGetValue(c, out var a))
            {
                latin.Append(a);
            }
            else if (Cyrillic.TryGetValue(c, out var r))
            {
                latin.Append(r);
            }
            else
            {
                latin.Append(c);
            }
        }

        // Skeleton: Latin letters and digits only, without the letters the scripts disagree on, no doubles.
        var key = new StringBuilder(latin.Length);
        foreach (var c in latin.ToString().Normalize(NormalizationForm.FormD))
        {
            if (c is < 'a' or > 'z' && c is < '0' or > '9')
            {
                continue;
            }

            if (c is 'h' or 'y' or 'j')
            {
                continue;
            }

            if (key.Length > 0 && key[^1] == c)
            {
                continue;
            }

            key.Append(c);
        }

        return key.ToString();
    }

    /// <summary>Digits of a phone number, for search by any part of it.</summary>
    public static string Digits(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : new string([.. text.Where(char.IsAsciiDigit)]);
}
