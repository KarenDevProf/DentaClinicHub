using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Testcontainers.Keycloak;

namespace DentClinicHub.IntegrationTests.Support;

/// <summary>Real Keycloak with the repository's realm file (infrastructure/keycloak/realm-dentclinichub.json).</summary>
public sealed class KeycloakFixture : IAsyncLifetime
{
    public const string Realm = "dentclinichub";
    public const string BffClientSecret = "local-dev-bff-secret-change-me";
    public const string AdminApiClientSecret = "local-dev-admin-api-secret-change-me";

    /// <summary>Dev user from the realm file (fixed id), password Local-Dev-Password-1.</summary>
    public const string OwnerEmail = "owner.kentron@demo.dentclinichub.test";
    public const string OwnerSubject = "10000000-0000-4000-8000-000000000001";
    public const string DevPassword = "Local-Dev-Password-1";

    private readonly KeycloakContainer _container = new KeycloakBuilder("keycloak/keycloak:26.4")
        .WithResourceMapping(
            File.ReadAllBytes(Path.Combine(RepositoryPaths.Root, "infrastructure", "keycloak", "realm-dentclinichub.json")),
            DotNet.Testcontainers.Builders.FilePath.Of("/opt/keycloak/data/import/realm-dentclinichub.json"))
        .WithCommand("--import-realm")
        .Build();

    /// <summary>e.g. http://127.0.0.1:32768 (no trailing slash).</summary>
    public string BaseUrl => _container.GetBaseAddress().TrimEnd('/');

    public string Issuer => $"{BaseUrl}/realms/{Realm}";

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Points the BFF client's redirect URIs to the test BFF (random port).</summary>
    public async Task SetBffRedirectAsync(string bffBaseUrl, CancellationToken ct)
    {
        using var http = new HttpClient();
        var token = await MasterAdminTokenAsync(http, ct);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var clients = await http.GetFromJsonAsync<JsonArray>(new Uri($"{BaseUrl}/admin/realms/{Realm}/clients?clientId=dentclinichub-bff"), ct);
        var client = clients![0]!.AsObject();
        var id = client["id"]!.GetValue<string>();
        client["redirectUris"] = new JsonArray($"{bffBaseUrl}/signin-oidc");
        client["attributes"]!["post.logout.redirect.uris"] = $"{bffBaseUrl}/signout-callback-oidc";

        using var response = await http.PutAsJsonAsync(new Uri($"{BaseUrl}/admin/realms/{Realm}/clients/{id}"), client, ct);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Client-credentials token of the admin-api client: valid signature and issuer, but not for the API audience.</summary>
    public async Task<string> AdminApiClientTokenAsync(CancellationToken ct)
    {
        using var http = new HttpClient();
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = "dentclinichub-admin-api",
            ["client_secret"] = AdminApiClientSecret,
        });
        using var response = await http.PostAsync(new Uri($"{Issuer}/protocol/openid-connect/token"), form, ct);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        return body!["access_token"]!.GetValue<string>();
    }

    private async Task<string> MasterAdminTokenAsync(HttpClient http, CancellationToken ct)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "admin-cli",
            ["username"] = KeycloakBuilder.DefaultUsername,
            ["password"] = KeycloakBuilder.DefaultPassword,
        });
        using var response = await http.PostAsync(new Uri($"{BaseUrl}/realms/master/protocol/openid-connect/token"), form, ct);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        return body!["access_token"]!.GetValue<string>();
    }
}
