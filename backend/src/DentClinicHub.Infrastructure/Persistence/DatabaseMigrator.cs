using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DentClinicHub.Infrastructure.Persistence;

/// <summary>Applies EF Core migrations. Run as a separate step (CLI "migrate"), not by every production instance.</summary>
public sealed partial class DatabaseMigrator(AppDbContext db, ILogger<DatabaseMigrator> logger)
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
        LogPending(logger, pending.Count);
        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying {Count} pending migration(s)")]
    private static partial void LogPending(ILogger logger, int count);
}
