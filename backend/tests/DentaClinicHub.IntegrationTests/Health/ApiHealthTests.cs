using System.Net;
using System.Net.Http.Json;
using DentaClinicHub.Contracts.System;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Health;

[Collection(DatabaseTestGroup.Name)]
public class ApiHealthTests(SqlServerFixture sql)
{
    private const string UnreachableDatabase =
        "Server=127.0.0.1,1;Database=None;User Id=sa;Password=x;TrustServerCertificate=True;Connect Timeout=2";

    [Fact]
    public async Task Live_is_healthy_even_without_database()
    {
        await using var factory = new ApiFactory(UnreachableDatabase);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_is_unhealthy_when_database_is_unreachable()
    {
        await using var factory = new ApiFactory(UnreachableDatabase);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Ready_is_healthy_with_real_sql_server()
    {
        await using var factory = new ApiFactory(sql.ServerConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Info_endpoint_returns_api_name()
    {
        await using var factory = new ApiFactory(sql.ServerConnectionString);
        using var client = factory.CreateClient();

        var info = await client.GetFromJsonAsync<ApiInfoResponse>(new Uri("/api/v1/info", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.NotNull(info);
        Assert.Equal("DentaClinicHub API", info.Name);
        Assert.Equal("Testing", info.Environment);
    }
}
