using DentaClinicHub.Api;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Support;

internal sealed class ApiFactory(string connectionString) : WebApplicationFactory<ApiMarker>
{
    /// <summary>Test-only AES key for patient data (32 bytes, base64).</summary>
    public const string PatientDataKey = "dGVzdC1vbmx5LXBhdGllbnQtZGF0YS1rZXktMzJieXQ=";

    public FakeIdentityProviderAdmin IdentityProvider { get; } = new();

    public InMemoryFileStorage Files { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        builder.UseSetting("PatientData:EncryptionKey", PatientDataKey);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IIdentityProviderAdmin>(IdentityProvider);
            services.AddSingleton<IFileStorage>(Files);
            services.AddSingleton<IMalwareScanner, FakeMalwareScanner>();
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = TestAuthHandler.SchemeName;
                o.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                o.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            });
        });
    }

    public HttpClient CreateClientAs(string? subject)
    {
        var client = CreateClient();
        if (subject is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.Header, subject);
        }

        return client;
    }
}
