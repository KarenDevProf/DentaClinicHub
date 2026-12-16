using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;

namespace DentaClinicHub.Bff.Endpoints;

/// <summary>
/// CSRF protection for state-changing requests (spec section 32): the Origin header must be an allowed origin and an
/// antiforgery token (from GET /bff/user) must be sent in the X-CSRF-TOKEN header or a form field.
/// </summary>
internal sealed class CsrfProtection(IAntiforgery antiforgery, IOptions<BffOptions> options)
{
    public const string HeaderName = "X-CSRF-TOKEN";

    public static bool IsUnsafe(string method) =>
        !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method));

    /// <summary>Returns null when the request is allowed, otherwise the reason.</summary>
    public async Task<string?> ValidateAsync(HttpContext context)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin) || !IsAllowedOrigin(context, origin))
        {
            return "Origin is missing or not allowed";
        }

        if (context.Request.Headers.TryGetValue("Sec-Fetch-Site", out var site)
            && site != "same-origin" && site != "none")
        {
            return "Cross-site request";
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context).ConfigureAwait(false);
            return null;
        }
        catch (AntiforgeryValidationException)
        {
            return "CSRF token is missing or invalid";
        }
    }

    private bool IsAllowedOrigin(HttpContext context, string origin)
    {
        var self = $"{context.Request.Scheme}://{context.Request.Host}";
        return string.Equals(origin, self, StringComparison.OrdinalIgnoreCase)
            || options.Value.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);
    }
}
