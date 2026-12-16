using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DentaClinicHub.Infrastructure.Persistence;

/// <summary>Applies EF Core migrations. Run as a separate step (CLI "migrate"), not by every production instance.</summary>
public sealed partial class DatabaseMigrator(AppDbContext db, ILogger<DatabaseMigrator> logger)
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
        LogPending(logger, pending.Count);
        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// For hosts that must not migrate (the Worker): waits until the database exists and has no pending migrations,
    /// so background jobs never run against an old schema. Throws after <paramref name="timeout"/>.
    /// </summary>
    public async Task WaitUntilUpToDateAsync(TimeSpan timeout, TimeSpan pollInterval, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (true)
        {
            string reason;
            try
            {
                var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).Count();
                if (pending == 0)
                {
                    return;
                }

                reason = $"{pending} pending migration(s)";
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Server not up or database not created yet (also when wrapped by the EF retry strategy).
                reason = ex.GetBaseException().Message;
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new InvalidOperationException($"The database is not up to date after {timeout}: {reason}");
            }

            LogWaiting(logger, reason);
            await Task.Delay(pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Waiting for database migrations: {Reason}")]
    private static partial void LogWaiting(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying {Count} pending migration(s)")]
    private static partial void LogPending(ILogger logger, int count);
}
