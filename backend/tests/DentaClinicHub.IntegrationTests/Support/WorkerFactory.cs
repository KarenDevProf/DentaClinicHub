using DentaClinicHub.Worker;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Support;

/// <summary>
/// The Worker host. With <paramref name="testAuth"/> the dashboard sign-in is replaced by <see cref="TestAuthHandler"/>
/// (the role check itself stays); without it the real cookie + Keycloak OIDC setup is used.
/// </summary>
internal sealed class WorkerFactory(
    IReadOnlyDictionary<string, string?> settings,
    bool testAuth,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<WorkerMarker>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            configureServices?.Invoke(services);
            if (!testAuth)
            {
                return;
            }

            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = TestAuthHandler.SchemeName;
                o.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                o.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                o.DefaultForbidScheme = TestAuthHandler.SchemeName;
            });
        });
    }
}

/// <summary>A clock the test moves by hand (outbox backoff).</summary>
internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;
}
