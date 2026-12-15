using System.Net;
using System.Net.Http.Json;
using DentClinicHub.Api;
using DentClinicHub.Contracts.System;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.MsSql;

namespace DentClinicHub.IntegrationTests.Health;

/// <summary>Shared SQL Server container (Testcontainers) for the API tests.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}

internal sealed class ApiFactory(string connectionString) : WebApplicationFactory<ApiMarker>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", connectionString);
    }
}

public class ApiHealthTests(SqlServerFixture sql) : IClassFixture<SqlServerFixture>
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
        await using var factory = new ApiFactory(sql.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Info_endpoint_returns_api_name()
    {
        await using var factory = new ApiFactory(sql.ConnectionString);
        using var client = factory.CreateClient();

        var info = await client.GetFromJsonAsync<ApiInfoResponse>(new Uri("/api/v1/info", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.NotNull(info);
        Assert.Equal("DentClinicHub API", info.Name);
        Assert.Equal("Testing", info.Environment);
    }
}
