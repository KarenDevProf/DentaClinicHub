using DentaClinicHub.Infrastructure.Maintenance;
using Hangfire;

namespace DentaClinicHub.Worker.Jobs;

/// <summary>Recurring Hangfire jobs (ADR 0018). Hangfire passes its own cancellation token for CancellationToken.None.</summary>
public sealed class MaintenanceJobs(PlatformCleanup cleanup)
{
    public const string IdempotencyCleanupId = "cleanup-idempotency-records";
    public const string OutboxCleanupId = "cleanup-processed-outbox";
    public const string ImportDraftsCleanupId = "cleanup-import-drafts";

    public static void Register(IRecurringJobManager jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        var utc = new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc };
        jobs.AddOrUpdate<MaintenanceJobs>(IdempotencyCleanupId, j => j.DeleteExpiredIdempotencyRecordsAsync(CancellationToken.None), Cron.Hourly(), utc);
        jobs.AddOrUpdate<MaintenanceJobs>(OutboxCleanupId, j => j.DeleteProcessedOutboxMessagesAsync(CancellationToken.None), Cron.Daily(3), utc);
        jobs.AddOrUpdate<MaintenanceJobs>(ImportDraftsCleanupId, j => j.DeleteStaleImportDraftsAsync(CancellationToken.None), Cron.Daily(4), utc);
    }

    [AutomaticRetry(Attempts = 3)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task<int> DeleteExpiredIdempotencyRecordsAsync(CancellationToken cancellationToken) =>
        cleanup.DeleteExpiredIdempotencyRecordsAsync(cancellationToken);

    [AutomaticRetry(Attempts = 3)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task<int> DeleteProcessedOutboxMessagesAsync(CancellationToken cancellationToken) =>
        cleanup.DeleteProcessedOutboxMessagesAsync(cancellationToken);

    [AutomaticRetry(Attempts = 3)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task<int> DeleteStaleImportDraftsAsync(CancellationToken cancellationToken) =>
        cleanup.DeleteStaleImportDraftsAsync(cancellationToken);
}
