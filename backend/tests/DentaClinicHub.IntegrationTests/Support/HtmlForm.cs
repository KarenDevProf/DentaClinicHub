using System.Net;
using System.Text.RegularExpressions;

namespace DentaClinicHub.IntegrationTests.Support;

/// <summary>Minimal HTML form reader for driving Keycloak's login pages without a browser.</summary>
internal sealed partial record HtmlForm(Uri Action, Dictionary<string, string> Fields)
{
    public static HtmlForm Parse(string html, Uri pageUri, string? formId = null)
    {
        var formMatch = formId is null
            ? FormRegex().Match(html)
            : Regex.Match(html, $@"<form[^>]*id=""{Regex.Escape(formId)}""[^>]*>(.*?)</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (!formMatch.Success)
        {
            throw new InvalidOperationException($"No form found on {pageUri}:\n{html[..Math.Min(html.Length, 2000)]}");
        }

        var action = ActionRegex().Match(formMatch.Value).Groups[1].Value;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match input in InputRegex().Matches(formMatch.Value))
        {
            var name = NameRegex().Match(input.Value);
            if (!name.Success)
            {
                continue;
            }

            var value = ValueRegex().Match(input.Value);
            fields[WebUtility.HtmlDecode(name.Groups[1].Value)] = value.Success ? WebUtility.HtmlDecode(value.Groups[1].Value) : string.Empty;
        }

        return new HtmlForm(new Uri(pageUri, WebUtility.HtmlDecode(action)), fields);
    }

    public async Task<HttpResponseMessage> SubmitAsync(HttpClient client, IDictionary<string, string> values, CancellationToken ct)
    {
        foreach (var (key, value) in values)
        {
            Fields[key] = value;
        }

        using var content = new FormUrlEncodedContent(Fields);
        return await client.PostAsync(Action, content, ct);
    }

    [GeneratedRegex(@"<form[^>]*>(.*?)</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FormRegex();

    [GeneratedRegex(@"action=""([^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex ActionRegex();

    [GeneratedRegex(@"<input[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex InputRegex();

    [GeneratedRegex(@"name=""([^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex NameRegex();

    [GeneratedRegex(@"value=""([^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex ValueRegex();
}
