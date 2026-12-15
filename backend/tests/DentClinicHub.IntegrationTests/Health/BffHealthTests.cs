using System.Net;
using DentClinicHub.Bff;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DentClinicHub.IntegrationTests.Health;

public class BffHealthTests
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Bff_health_endpoints_are_healthy(string path)
    {
        await using var factory = new WebApplicationFactory<BffMarker>();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
