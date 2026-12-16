using DentaClinicHub.Contracts;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace DentaClinicHub.Bff.Endpoints;

internal static class BffEndpoints
{
    public static void MapBffEndpoints(this IEndpointRouteBuilder app)
    {
        var bff = app.MapGroup("/bff");

        // Starts the OIDC login (authorization code + PKCE). Only local return URLs are accepted (no open redirect).
        bff.MapGet("/login", (string? returnUrl) =>
        {
            var target = IsLocalUrl(returnUrl) ? returnUrl! : "/";
            return Results.Challenge(new AuthenticationProperties { RedirectUri = target }, [OpenIdConnectDefaults.AuthenticationScheme]);
        });

        // Who is signed in, plus the CSRF token for mutations. 401 when there is no session.
        bff.MapGet("/user", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var user = context.User;
            if (user.Identity?.IsAuthenticated != true)
            {
                return Results.Unauthorized();
            }

            var tokens = antiforgery.GetAndStoreTokens(context);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new BffUserResponse(
                user.FindFirst("sub")?.Value ?? string.Empty,
                user.FindFirst("name")?.Value ?? user.FindFirst("preferred_username")?.Value ?? string.Empty,
                user.FindFirst("email")?.Value,
                tokens.RequestToken ?? string.Empty));
        });

        // Ends the BFF session and the Keycloak session (RP-initiated logout). Form POST with the CSRF token.
        bff.MapPost("/logout", async (HttpContext context, CsrfProtection csrf) =>
        {
            if (await csrf.ValidateAsync(context) is { } reason)
            {
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: reason);
            }

            if (context.User.Identity?.IsAuthenticated != true)
            {
                return Results.Redirect("/");
            }

            return Results.SignOut(
                new AuthenticationProperties { RedirectUri = "/" },
                [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]);
        }).DisableAntiforgery();
    }

    private static bool IsLocalUrl(string? url) =>
        !string.IsNullOrEmpty(url)
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'));
}
