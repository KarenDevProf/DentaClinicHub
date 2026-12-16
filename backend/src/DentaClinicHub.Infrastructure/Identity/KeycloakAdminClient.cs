using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using DentaClinicHub.Application.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DentaClinicHub.Infrastructure.Identity;

/// <summary>Keycloak Admin REST API with a client-credentials token (service account, least privilege).</summary>
internal sealed partial class KeycloakAdminClient(
    HttpClient http,
    IOptions<KeycloakAdminOptions> options,
    TimeProvider clock,
    ILogger<KeycloakAdminClient> logger) : IIdentityProviderAdmin
{
    private static readonly string[] SetupActions = ["UPDATE_PASSWORD", "CONFIGURE_TOTP", "VERIFY_EMAIL"];
    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static (string Token, DateTimeOffset ExpiresAt)? _token;

    private KeycloakAdminOptions Options => options.Value;

    public string Issuer => Options.Issuer;

    public async Task<string?> FindUserIdByEmailAsync(string email, CancellationToken cancellationToken)
    {
        using var request = await AuthorizedAsync(HttpMethod.Get,
            $"admin/realms/{Options.Realm}/users?email={Uri.EscapeDataString(email)}&exact=true&briefRepresentation=true",
            cancellationToken).ConfigureAwait(false);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var users = await response.Content.ReadFromJsonAsync<List<KeycloakUser>>(cancellationToken).ConfigureAwait(false);
        return users?.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase))?.Id;
    }

    public async Task<string> CreateUserAsync(string email, string displayName, CancellationToken cancellationToken)
    {
        var (first, last) = SplitName(displayName);
        using var request = await AuthorizedAsync(HttpMethod.Post, $"admin/realms/{Options.Realm}/users", cancellationToken).ConfigureAwait(false);
        request.Content = JsonContent.Create(new
        {
            username = email,
            email,
            firstName = first,
            lastName = last,
            enabled = true,
            emailVerified = false,
            requiredActions = SetupActions,
        });

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            // Created concurrently: use the existing account.
            return await FindUserIdByEmailAsync(email, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Keycloak reported a conflict but the user was not found.");
        }

        response.EnsureSuccessStatusCode();
        var location = response.Headers.Location ?? throw new InvalidOperationException("Keycloak did not return the user location.");
        return location.Segments[^1];
    }

    public async Task<bool> SendAccountSetupEmailAsync(string userId, CancellationToken cancellationToken)
    {
        var query = $"client_id={Uri.EscapeDataString(Options.SetupEmailClientId)}&lifespan={Options.SetupEmailLifespanSeconds}";
        if (!string.IsNullOrEmpty(Options.SetupEmailRedirectUri))
        {
            query += "&redirect_uri=" + Uri.EscapeDataString(Options.SetupEmailRedirectUri);
        }

        using var request = await AuthorizedAsync(HttpMethod.Put,
            $"admin/realms/{Options.Realm}/users/{Uri.EscapeDataString(userId)}/execute-actions-email?{query}",
            cancellationToken).ConfigureAwait(false);
        request.Content = JsonContent.Create(SetupActions);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return true;
        }

        LogEmailFailed(logger, (int)response.StatusCode);
        return false;
    }

    private async Task<HttpRequestMessage> AuthorizedAsync(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        var token = await GetTokenAsync(cancellationToken).ConfigureAwait(false);
        var request = new HttpRequestMessage(method, new Uri(new Uri(Options.BaseUrl.TrimEnd('/') + "/"), path));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (_token is { } cached && cached.ExpiresAt > now)
        {
            return cached.Token;
        }

        await TokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_token is { } again && again.ExpiresAt > now)
            {
                return again.Token;
            }

            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = Options.AdminClientId,
                ["client_secret"] = Options.AdminClientSecret,
            });
            var tokenUrl = new Uri($"{Options.BaseUrl.TrimEnd('/')}/realms/{Options.Realm}/protocol/openid-connect/token");
            using var response = await http.PostAsync(tokenUrl, form, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Empty token response from Keycloak.");

            // Refresh 30 s before expiry.
            _token = (body.AccessToken, now.AddSeconds(Math.Max(body.ExpiresIn - 30, 0)));
            return body.AccessToken;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    private static (string First, string Last) SplitName(string displayName)
    {
        var parts = displayName.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => (string.Empty, string.Empty),
            1 => (parts[0], string.Empty),
            _ => (parts[0], parts[1]),
        };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Keycloak did not send the account setup email (HTTP {StatusCode}). Check SMTP settings of the realm.")]
    private static partial void LogEmailFailed(ILogger logger, int statusCode);

    private sealed record KeycloakUser(string Id, string? Email);

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
