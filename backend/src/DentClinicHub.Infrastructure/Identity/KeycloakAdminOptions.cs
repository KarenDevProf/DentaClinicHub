namespace DentClinicHub.Infrastructure.Identity;

public sealed class KeycloakAdminOptions
{
    public const string Section = "Keycloak";

    /// <summary>Server URL reachable from the API (inside Docker: http://keycloak:8080).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    public string Realm { get; set; } = "dentclinichub";

    /// <summary>Public issuer of tokens, e.g. http://localhost:8080/realms/dentclinichub.</summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>Service-account client with realm-management manage-users.</summary>
    public string AdminClientId { get; set; } = "dentclinichub-admin-api";

    public string AdminClientSecret { get; set; } = string.Empty;

    /// <summary>Client and redirect used in the setup email link (the Business app login).</summary>
    public string SetupEmailClientId { get; set; } = "dentclinichub-bff";

    /// <summary>
    /// Optional; must be one of the client's valid redirect URIs. Without it Keycloak shows a link to the client's
    /// base URL after the setup.
    /// </summary>
    public string? SetupEmailRedirectUri { get; set; }

    /// <summary>Lifespan of the setup link.</summary>
    public int SetupEmailLifespanSeconds { get; set; } = 72 * 3600;
}
