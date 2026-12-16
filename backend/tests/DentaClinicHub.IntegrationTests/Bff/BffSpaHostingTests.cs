using System.Net;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;

namespace DentaClinicHub.IntegrationTests.Bff;

/// <summary>The BFF serves the built Business app: client routes get index.html, BFF/API paths never do.</summary>
public sealed class BffSpaHostingTests : IDisposable
{
    private const string IndexMarker = "<!-- business-app-test -->";
    private readonly DirectoryInfo _webRoot = Directory.CreateTempSubdirectory("dch-bff-wwwroot-");
    private readonly BffFactory _factory;

    public BffSpaHostingTests()
    {
        File.WriteAllText(Path.Combine(_webRoot.FullName, "index.html"), $"<!doctype html><html>{IndexMarker}</html>");
        Directory.CreateDirectory(Path.Combine(_webRoot.FullName, "assets"));
        File.WriteAllText(Path.Combine(_webRoot.FullName, "assets", "index-abc123.js"), "console.log('app');");
        _factory = new BffFactory(new Dictionary<string, string?>
        {
            [WebHostDefaults.WebRootKey] = _webRoot.FullName,

            // Not called by these tests; only needed for the proxy and OIDC configuration to load.
            ["Bff:ApiBaseUrl"] = "http://127.0.0.1:9",
            ["Bff:Oidc:Authority"] = "http://127.0.0.1:9/realms/dentaclinichub",
            ["Bff:Oidc:ClientSecret"] = "unused",
            ["Bff:Oidc:RequireHttpsMetadata"] = "false",
        });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/")]
    [InlineData("/t/00000000-0000-4000-8000-00000000000a/staff")]
    public async Task Client_routes_get_the_app_with_security_headers(string path)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(IndexMarker, await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());

        // Not "no-referrer": that makes browsers send "Origin: null" on same-origin POSTs, which fails the CSRF check.
        Assert.Equal("same-origin", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task Hashed_assets_are_cached_long()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri("/assets/index-abc123.js", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("public, max-age=31536000, immutable", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("/bff/unknown")]
    [InlineData("/api/unknown")]
    public async Task Unknown_bff_and_api_paths_never_get_the_app(string path)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // /api without a session is 401 from the proxy guard; /bff is 404. Never the app's index.html.
        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized, $"Got {response.StatusCode}");
        Assert.DoesNotContain(IndexMarker, await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Session_endpoint_is_not_replaced_by_the_app()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri("/bff/user", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    public void Dispose()
    {
        _factory.Dispose();
        _webRoot.Delete(recursive: true);
    }
}
