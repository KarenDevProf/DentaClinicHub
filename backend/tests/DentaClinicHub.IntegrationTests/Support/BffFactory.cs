using DentaClinicHub.Bff;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DentaClinicHub.IntegrationTests.Support;

internal sealed class BffFactory(IReadOnlyDictionary<string, string?> settings) : WebApplicationFactory<BffMarker>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }
    }
}
