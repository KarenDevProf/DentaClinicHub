using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DentaClinicHub.Infrastructure.HealthChecks;

/// <summary>
/// Readiness check: connects to the SQL Server instance and runs SELECT 1.
/// It checks the server (master), not the application database: the database is created by EF migrations
/// in task 1.2, where this check is extended with a DbContext/migrations check.
/// </summary>
internal sealed class SqlServerHealthCheck : IHealthCheck
{
    private readonly string _connectionString;

    public SqlServerHealthCheck(string connectionString)
    {
        _connectionString = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" }.ConnectionString;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy();
        }
#pragma warning disable CA1031 // A health check reports any failure as Unhealthy.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // No connection string or server details in the description.
            return new HealthCheckResult(context.Registration.FailureStatus, "SQL Server is not reachable.", ex);
        }
    }
}
