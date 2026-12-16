using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DentaClinicHub.IntegrationTests.Support;

/// <summary>
/// Test-only authentication: the "X-Test-Sub" header becomes the token subject, issuer is <see cref="Issuer"/>.
/// Exists only in this test project; the API itself validates real JWTs.
/// </summary>
internal sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string Header = "X-Test-Sub";

    /// <summary>Comma-separated platform roles ("roles" claims), used by the Worker dashboard tests.</summary>
    public const string RolesHeader = "X-Test-Roles";
    public const string Issuer = "https://idp.test/realms/dentaclinichub";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(Header, out var subject) || string.IsNullOrEmpty(subject))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        List<Claim> claims = [new Claim("sub", subject.ToString(), ClaimValueTypes.String, Issuer), new Claim("iss", Issuer)];
        if (Request.Headers.TryGetValue(RolesHeader, out var roles))
        {
            claims.AddRange(roles.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).Select(r => new Claim("roles", r)));
        }

        var identity = new ClaimsIdentity(claims, SchemeName, "name", "roles");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
