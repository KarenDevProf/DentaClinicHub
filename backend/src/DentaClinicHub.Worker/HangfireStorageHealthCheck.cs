using Hangfire;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DentaClinicHub.Worker;

/// <summary>Readiness: the Hangfire tables in SQL Server answer (job counters can be read).</summary>
internal sealed class HangfireStorageHealthCheck(JobStorage storage) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var stats = storage.GetMonitoringApi().GetStatistics();
            return Task.FromResult(HealthCheckResult.Healthy(data: new Dictionary<string, object>
            {
                ["servers"] = stats.Servers,
                ["failed"] = stats.Failed,
            }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Hangfire storage is not reachable.", ex));
        }
    }
}
