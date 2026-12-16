using DentaClinicHub.Infrastructure.Outbox;
using DentaClinicHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DentaClinicHub.Infrastructure.Maintenance;

/// <summary>
/// Housekeeping run by the Worker on a schedule (ADR 0018). Deletes go in small batches so they never hold long locks.
/// These are platform jobs over all clinics: plain SQL by expiry time, without loading rows and without bypassing
/// tenant filters through EF (no IgnoreQueryFilters). Nothing else is touched.
/// </summary>
public sealed partial class PlatformCleanup(AppDbContext db, TimeProvider clock, IOptions<OutboxOptions> outboxOptions, ILogger<PlatformCleanup> logger)
{
    private const int BatchSize = 5000;

    public static readonly TimeSpan ImportDraftLifetime = TimeSpan.FromDays(7);

    /// <summary>Idempotency keys live 24 hours (ADR 0013); afterwards the same key is a new request.</summary>
    public async Task<int> DeleteExpiredIdempotencyRecordsAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var total = 0;
        int deleted;
        do
        {
            deleted = await db.Database.ExecuteSqlAsync(
                $"DELETE TOP ({BatchSize}) FROM dbo.IdempotencyRecords WHERE ExpiresAtUtc <= {now}",
                cancellationToken).ConfigureAwait(false);
            total += deleted;
        }
        while (deleted == BatchSize);

        LogDeleted(logger, total, "IdempotencyRecords");
        return total;
    }

    /// <summary>Processed outbox messages older than the retention; their delivery records go with them (cascade).</summary>
    public async Task<int> DeleteProcessedOutboxMessagesAsync(CancellationToken cancellationToken)
    {
        var before = clock.GetUtcNow() - outboxOptions.Value.ProcessedRetention;
        var total = 0;
        int deleted;
        do
        {
            deleted = await db.Database.ExecuteSqlAsync(
                $"DELETE TOP ({BatchSize}) FROM dbo.OutboxMessages WHERE ProcessedAtUtc IS NOT NULL AND ProcessedAtUtc < {before}",
                cancellationToken).ConfigureAwait(false);
            total += deleted;
        }
        while (deleted == BatchSize);

        LogDeleted(logger, total, "OutboxMessages");
        return total;
    }

    /// <summary>
    /// Import drafts nobody committed or discarded within <see cref="ImportDraftLifetime"/> (task 3.10): the batch and its
    /// rows (cascade), which still hold the file's cells. Never touches committed imports.
    /// </summary>
    public async Task<int> DeleteStaleImportDraftsAsync(CancellationToken cancellationToken)
    {
        var before = clock.GetUtcNow() - ImportDraftLifetime;
        var total = 0;
        int deleted;
        do
        {
            // Each batch cascades to up to 2000 rows, so delete few batches per statement.
            deleted = await db.Database.ExecuteSqlAsync(
                $"DELETE TOP (50) FROM dbo.ImportBatches WHERE Status = 'Draft' AND CreatedAtUtc < {before}",
                cancellationToken).ConfigureAwait(false);
            total += deleted;
        }
        while (deleted == 50);

        LogDeleted(logger, total, "ImportBatches");
        return total;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cleanup deleted {Count} row(s) from {Table}")]
    private static partial void LogDeleted(ILogger logger, int count, string table);
}
