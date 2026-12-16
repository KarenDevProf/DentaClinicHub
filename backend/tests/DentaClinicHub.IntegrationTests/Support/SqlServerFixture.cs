using Testcontainers.MsSql;

namespace DentaClinicHub.IntegrationTests.Support;

/// <summary>One SQL Server container (Testcontainers) for the whole test assembly.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ServerConnectionString => _container.GetConnectionString();

    /// <summary>Connection string to a separate database on the shared server.</summary>
    public string DatabaseConnectionString(string database) =>
        new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(ServerConnectionString) { InitialCatalog = database }.ConnectionString;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class DatabaseTestGroup : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "Database";
}
