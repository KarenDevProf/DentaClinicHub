using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Patients;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.Infrastructure.Persistence;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Worker.Jobs;

/// <summary>
/// Nightly recall recalculation for every clinic (task 3.9, ADR 0019). Completed visits update recall items at once
/// through the outbox; this run catches changed recall rules on services. Each clinic runs in its own scope and tenant.
/// </summary>
public sealed partial class RecallJobs(IServiceScopeFactory scopes, ILogger<RecallJobs> logger)
{
    public const string RecalculateId = "recall-recalculate";

    public static void Register(IRecurringJobManager jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        jobs.AddOrUpdate<RecallJobs>(RecalculateId, j => j.RecalculateAllAsync(CancellationToken.None), Cron.Daily(2), new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    }

    [AutomaticRetry(Attempts = 3)]
    [DisableConcurrentExecution(timeoutInSeconds: 1800)]
    public async Task<int> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        List<Guid> tenantIds;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // Tenants is a platform table: listing clinic ids needs no tenant context.
            tenantIds = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Tenants.AsNoTracking()
                .Where(t => t.Status != TenantStatus.Suspended)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);
        }

        var items = 0;
        foreach (var tenantId in tenantIds)
        {
            await using var scope = scopes.CreateAsyncScope();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>().UseTenant(tenantId))
            {
                items += await scope.ServiceProvider.GetRequiredService<RecallService>().RecalculateAsync(null, cancellationToken);
            }
        }

        LogDone(logger, tenantIds.Count, items);
        return items;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Recall recalculated for {Clinics} clinic(s), {Items} item(s)")]
    private static partial void LogDone(ILogger logger, int clinics, int items);
}
