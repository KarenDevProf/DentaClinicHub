using DentaClinicHub.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace DentaClinicHub.Api;

internal static class HealthEndpoints
{
    /// <summary>
    /// /health/live — the process is up (no dependencies checked).
    /// /health/ready — dependencies (SQL Server) are reachable.
    /// </summary>
    public static void MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(DependencyInjection.ReadyTag),
        });
    }
}
