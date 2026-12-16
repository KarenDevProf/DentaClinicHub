namespace DentaClinicHub.Bff;

public sealed class BffOptions
{
    public const string Section = "Bff";

    /// <summary>Base URL of DentaClinicHub.Api, reachable from the BFF.</summary>
    public string ApiBaseUrl { get; set; } = string.Empty;

    /// <summary>Browser origins allowed to send mutations (the Business app origin).</summary>
    public string[] AllowedOrigins { get; set; } = [];

    /// <summary>Session cookie name. "__Host-" prefix in production (requires HTTPS, no Domain, Path=/).</summary>
    public string CookieName { get; set; } = "__Host-dch-business";

    public OidcOptions Oidc { get; set; } = new();

    public sealed class OidcOptions
    {
        /// <summary>Realm URL reachable from the BFF (metadata and token endpoint).</summary>
        public string Authority { get; set; } = string.Empty;

        public string ClientId { get; set; } = "dentaclinichub-bff";

        public string ClientSecret { get; set; } = string.Empty;

        public bool RequireHttpsMetadata { get; set; } = true;
    }
}
