using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using DentaClinicHub.Application.Identity;
using DentaClinicHub.Application.Tenancy;
using DentaClinicHub.Contracts;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.Infrastructure.Persistence;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Auth;

/// <summary>
/// The whole sign-in chain with real components: browser (HttpClient with cookies) → BFF → Keycloak login with
/// password and mandatory OTP → BFF session → proxied API call with a real access token → SQL Server.
/// </summary>
/// <summary>Keycloak + API + BFF on real ports, shared by the tests of one class.</summary>
public sealed class KeycloakEnvironment(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly KeycloakFixture _keycloak = new();
    private RealAuthApiFactory _api = null!;
    private BffFactory _bff = null!;
    private WorkerFactory _worker = null!;
    private string _apiUrl = null!;
    private string _workerUrl = null!;
    private string _bffUrl = null!;
    private Guid _tenantId;

    public KeycloakFixture Keycloak => _keycloak;

    internal RealAuthApiFactory Api => _api;

    public string ApiUrl => _apiUrl;

    public string BffUrl => _bffUrl;

    public string WorkerUrl => _workerUrl;

    public Guid TenantId => _tenantId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _keycloak.InitializeAsync();

        var database = sql.DatabaseConnectionString("dch_e2e_" + Guid.NewGuid().ToString("N")[..8]);
        var apiPort = FreePort.Next();
        _apiUrl = $"http://127.0.0.1:{apiPort}";
        _api = new RealAuthApiFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = database,
            ["Auth:Authority"] = _keycloak.Issuer,
            ["Auth:ValidIssuer"] = _keycloak.Issuer,
            ["Auth:Audience"] = "dentaclinichub-api",
            ["Auth:RequireHttpsMetadata"] = "false",
            ["Keycloak:BaseUrl"] = _keycloak.BaseUrl,
            ["Keycloak:Issuer"] = _keycloak.Issuer,
            ["Keycloak:AdminClientSecret"] = KeycloakFixture.AdminApiClientSecret,
        });
        _api.UseKestrel(apiPort);
        _api.StartServer();

        var bffPort = FreePort.Next();
        _bffUrl = $"http://127.0.0.1:{bffPort}";
        _bff = new BffFactory(new Dictionary<string, string?>
        {
            ["Bff:ApiBaseUrl"] = _apiUrl,
            ["Bff:CookieName"] = "dch-test",
            ["Bff:Oidc:Authority"] = _keycloak.Issuer,
            ["Bff:Oidc:ClientSecret"] = KeycloakFixture.BffClientSecret,
            ["Bff:Oidc:RequireHttpsMetadata"] = "false",
        });
        _bff.UseKestrel(bffPort);
        _bff.StartServer();
        await _keycloak.SetBffRedirectAsync(_bffUrl, Ct);

        // A clinic whose owner is the Keycloak dev user (linked by issuer + subject).
        await using var scope = _api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().MigrateAsync(Ct);

        // The Worker with its real dashboard sign-in (cookie + Keycloak OIDC), background processing off.
        var workerPort = FreePort.Next();
        _workerUrl = $"http://127.0.0.1:{workerPort}";
        _worker = new WorkerFactory(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = database,
                ["Worker:ProcessingEnabled"] = "false",
                ["Worker:Dashboard:Authority"] = _keycloak.Issuer,
                ["Worker:Dashboard:ClientSecret"] = KeycloakFixture.WorkerClientSecret,
                ["Worker:Dashboard:RequireHttpsMetadata"] = "false",
            },
            testAuth: false);
        _worker.UseKestrel(workerPort);
        _worker.StartServer();
        await _keycloak.SetWorkerRedirectAsync(_workerUrl, Ct);
        _tenantId = await scope.ServiceProvider.GetRequiredService<TenantProvisioningService>()
            .CreateTenantAsync("E2E Clinic", KeycloakFixture.OwnerEmail, "Demo Owner Kentron", true, Ct);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = await db.Users.SingleAsync(u => u.Email == KeycloakFixture.OwnerEmail, Ct);
        owner.LinkIdentity(_keycloak.Issuer, KeycloakFixture.OwnerSubject);
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _worker.DisposeAsync();
        await _bff.DisposeAsync();
        await _api.DisposeAsync();
        await _keycloak.DisposeAsync();
    }

}

[Collection(DatabaseTestGroup.Name)]
public sealed partial class KeycloakEndToEndTests(KeycloakEnvironment env) : IClassFixture<KeycloakEnvironment>
{
    private KeycloakFixture _keycloak => env.Keycloak;

    private string _apiUrl => env.ApiUrl;

    private string _bffUrl => env.BffUrl;

    private Guid _tenantId => env.TenantId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Staff_signs_in_with_password_and_otp_then_uses_the_api_through_the_bff()
    {
        using var browser = NewBrowser();

        // Not signed in yet.
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync(Bff("/bff/user"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync(Bff("/api/v1/me/tenants"), Ct)).StatusCode);

        await SignInAsync(browser);

        var user = await browser.GetFromJsonAsync<BffUserResponse>(Bff("/bff/user"), Ct);
        Assert.NotNull(user);
        Assert.Equal(KeycloakFixture.OwnerSubject, user.Subject);
        Assert.False(string.IsNullOrEmpty(user.CsrfToken));

        // The session cookie is an opaque key: no token in the browser.
        var cookies = browser.Cookies.GetCookies(new Uri(_bffUrl)).Cast<Cookie>().ToList();
        Assert.Contains(cookies, c => c.Name.StartsWith("dch-test", StringComparison.Ordinal) && c.HttpOnly);
        Assert.DoesNotContain(cookies, c => c.Value.StartsWith("eyJ", StringComparison.Ordinal));

        // GET through the proxy: the BFF adds the access token, the API validates it and finds the user.
        var tenants = await browser.GetFromJsonAsync<List<MyTenantResponse>>(Bff("/api/v1/me/tenants"), Ct);
        Assert.Equal([_tenantId], tenants!.Select(t => t.TenantId));

        // Mutations need the CSRF token and an allowed Origin.
        var acceptUrl = Bff($"/api/v1/me/invitations/{_tenantId}/accept");
        using (var noCsrf = new HttpRequestMessage(HttpMethod.Post, acceptUrl))
        {
            noCsrf.Headers.Add("Origin", _bffUrl);
            Assert.Equal(HttpStatusCode.Forbidden, (await browser.SendAsync(noCsrf, Ct)).StatusCode);
        }

        using (var wrongOrigin = new HttpRequestMessage(HttpMethod.Post, acceptUrl))
        {
            wrongOrigin.Headers.Add("Origin", "https://evil.example");
            wrongOrigin.Headers.Add("X-CSRF-TOKEN", user.CsrfToken);
            Assert.Equal(HttpStatusCode.Forbidden, (await browser.SendAsync(wrongOrigin, Ct)).StatusCode);
        }

        using (var valid = new HttpRequestMessage(HttpMethod.Post, acceptUrl))
        {
            valid.Headers.Add("Origin", _bffUrl);
            valid.Headers.Add("X-CSRF-TOKEN", user.CsrfToken);

            // Reaches the API (no pending invitation there, so 404) — CSRF checks passed.
            Assert.Equal(HttpStatusCode.NotFound, (await browser.SendAsync(valid, Ct)).StatusCode);
        }

        // Logout ends the BFF session.
        using var logout = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = user.CsrfToken });
        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, Bff("/bff/logout")) { Content = logout };
        logoutRequest.Headers.Add("Origin", _bffUrl);
        var logoutResponse = await browser.SendAsync(logoutRequest, Ct);

        // BFF → Keycloak end-session → back to the BFF start page ("/" is served by the Business app from task 1.4).
        Assert.Equal(Bff("/"), logoutResponse.RequestMessage!.RequestUri);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync(Bff("/bff/user"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Superadmin_opens_the_hangfire_dashboard_after_password_and_otp()
    {
        using var browser = NewBrowser();
        var jobs = await SignInAsync(browser, new Uri($"{env.WorkerUrl}/jobs"), KeycloakFixture.SuperAdminEmail, expectSuccess: true);

        Assert.Equal(new Uri($"{env.WorkerUrl}/jobs"), jobs.RequestMessage!.RequestUri);
        Assert.Contains("DentaClinicHub Worker", await jobs.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var cookies = browser.Cookies.GetCookies(new Uri(env.WorkerUrl)).Cast<Cookie>().ToList();
        Assert.Contains(cookies, c => c.Name.StartsWith("__Host-dch-worker", StringComparison.Ordinal) && c.HttpOnly);
    }

    [Fact]
    public async Task Clinic_staff_without_the_superadmin_role_get_403_on_the_dashboard()
    {
        using var browser = NewBrowser();
        var jobs = await SignInAsync(browser, new Uri($"{env.WorkerUrl}/jobs"), KeycloakFixture.DoctorEmail, expectSuccess: false);

        Assert.Equal(HttpStatusCode.Forbidden, jobs.StatusCode);
        Assert.Equal(new Uri($"{env.WorkerUrl}/jobs"), jobs.RequestMessage!.RequestUri);
    }

    [Fact]
    public async Task Api_rejects_missing_and_wrong_audience_tokens()
    {
        using var http = new HttpClient();
        var url = new Uri($"{_apiUrl}/api/v1/me/tenants");

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync(url, Ct)).StatusCode);

        // Signed by the same realm, but issued to another client (audience is not dentaclinichub-api).
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await _keycloak.AdminApiClientTokenAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(request, Ct)).StatusCode);

        using var forged = new HttpRequestMessage(HttpMethod.Get, url);
        forged.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "eyJhbGciOiJub25lIn0.eyJzdWIiOiJ4In0.");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(forged, Ct)).StatusCode);
    }

    [Fact]
    public async Task Keycloak_admin_client_creates_and_finds_staff_accounts()
    {
        await using var scope = env.Api.Services.CreateAsyncScope();
        var idp = scope.ServiceProvider.GetRequiredService<IIdentityProviderAdmin>();

        var id = await idp.CreateUserAsync("invited.nurse@e2e.test", "Invited Nurse", Ct);
        var found = await idp.FindUserIdByEmailAsync("invited.nurse@e2e.test", Ct);
        var again = await idp.CreateUserAsync("invited.nurse@e2e.test", "Invited Nurse", Ct);

        Assert.Equal(id, found);
        Assert.Equal(id, again);
        Assert.Equal(_keycloak.Issuer, idp.Issuer);

        // No SMTP server in this test: sending fails gracefully instead of throwing.
        Assert.False(await idp.SendAccountSetupEmailAsync(id, Ct));
    }

    private Task<HttpResponseMessage> SignInAsync(BrowserClient browser) =>
        SignInAsync(browser, Bff("/bff/login?returnUrl=/bff/user"), KeycloakFixture.OwnerEmail, expectSuccess: true);

    private static async Task<HttpResponseMessage> SignInAsync(BrowserClient browser, Uri start, string email, bool expectSuccess)
    {
        // 1. The app redirects to Keycloak; the login page has the username/password form.
        var loginPage = await browser.GetAsync(start, Ct);
        var html = await loginPage.Content.ReadAsStringAsync(Ct);
        Assert.True(loginPage.IsSuccessStatusCode, html);
        var form = HtmlForm.Parse(html, loginPage.RequestMessage!.RequestUri!, "kc-form-login");

        // 2. Password. The realm requires OTP, so a user without OTP must configure it now.
        var otpSetup = await form.SubmitAsync(browser, new Dictionary<string, string>
        {
            ["username"] = email,
            ["password"] = KeycloakFixture.DevPassword,
        }, Ct);
        html = await otpSetup.Content.ReadAsStringAsync(Ct);
        var secret = TotpSecretRegex().Match(html);
        Assert.True(secret.Success, "Expected the OTP setup page:\n" + html[..Math.Min(html.Length, 3000)]);

        // 3. OTP from the secret, as an authenticator app would compute it.
        var totpForm = HtmlForm.Parse(html, otpSetup.RequestMessage!.RequestUri!, "kc-totp-settings-form");
        var afterOtp = await totpForm.SubmitAsync(browser, new Dictionary<string, string>
        {
            ["totp"] = Totp.Code(WebUtility.HtmlDecode(secret.Groups[1].Value), DateTimeOffset.UtcNow),
            ["userLabel"] = "e2e",
        }, Ct);
        html = await afterOtp.Content.ReadAsStringAsync(Ct);

        // 4. Keycloak answers with an auto-submitting form_post to the app's callback.
        var callback = HtmlForm.Parse(html, afterOtp.RequestMessage!.RequestUri!);
        Assert.EndsWith("/signin-oidc", callback.Action.AbsolutePath, StringComparison.Ordinal);
        var signedIn = await callback.SubmitAsync(browser, new Dictionary<string, string>(), Ct);
        if (expectSuccess)
        {
            Assert.True(signedIn.IsSuccessStatusCode, await signedIn.Content.ReadAsStringAsync(Ct));
        }

        return signedIn;
    }

    private Uri Bff(string path) => new($"{_bffUrl}{path}");

    private static BrowserClient NewBrowser() => new();

    [GeneratedRegex(@"id=""totpSecret""[^>]*value=""([^""]+)""")]
    private static partial Regex TotpSecretRegex();

    /// <summary>
    /// HttpClient that keeps cookies and follows redirects across hosts, like a browser on http://localhost.
    /// Browsers send Secure cookies to localhost over HTTP; CookieContainer does not, so this handler stores
    /// cookies without the Secure flag. Test-only.
    /// </summary>
    private sealed class BrowserClient : HttpClient
    {
        private BrowserClient(BrowserHandler handler)
            : base(handler, disposeHandler: true)
        {
            Cookies = handler.Cookies;
        }

        public BrowserClient()
            : this(new BrowserHandler())
        {
        }

        public CookieContainer Cookies { get; }
    }

    private sealed partial class BrowserHandler : DelegatingHandler
    {
        public BrowserHandler()
            : base(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
        {
        }

        public CookieContainer Cookies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            for (var hop = 0; ; hop++)
            {
                var header = Cookies.GetCookieHeader(request.RequestUri!);
                if (header.Length > 0)
                {
                    request.Headers.Remove("Cookie");
                    request.Headers.Add("Cookie", header);
                }

                var response = await base.SendAsync(request, cancellationToken);
                if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
                {
                    foreach (var setCookie in setCookies)
                    {
                        Cookies.SetCookies(request.RequestUri!, SecureFlagRegex().Replace(setCookie, string.Empty));
                    }
                }

                var status = (int)response.StatusCode;
                if (status is < 300 or >= 400 || response.Headers.Location is null || hop > 20)
                {
                    response.RequestMessage = request;
                    return response;
                }

                var next = new Uri(request.RequestUri!, response.Headers.Location);
                var method = status is 307 or 308 ? request.Method : HttpMethod.Get;
                request = new HttpRequestMessage(method, next);
                response.Dispose();
            }
        }

        [GeneratedRegex(@";\s*secure(?=;|$)", RegexOptions.IgnoreCase)]
        private static partial Regex SecureFlagRegex();
    }
}
