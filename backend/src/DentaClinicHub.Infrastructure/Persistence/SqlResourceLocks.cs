using System.Data;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Domain.Scheduling;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Infrastructure.Persistence;

/// <summary>SQL Server application locks owned by the transaction (released on commit or rollback).</summary>
internal sealed class SqlResourceLocks(AppDbContext db) : IResourceLocks
{
    /// <summary>How long a booking waits for another booking of the same doctor or chair.</summary>
    internal static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private const string Sql = """
        DECLARE @r int;
        EXEC @r = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @timeout;
        SET @result = @r;
        """;

    public async Task<T> RunLockedAsync<T>(IReadOnlyCollection<string> resources, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(work);
        var ordered = resources.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        // With retries on transient faults the whole unit is repeated, so it starts from a clean change tracker.
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);
            foreach (var resource in ordered)
            {
                await AcquireAsync(resource, ct).ConfigureAwait(false);
            }

            var result = await work(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return result;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task AcquireAsync(string resource, CancellationToken cancellationToken)
    {
        var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlRawAsync(
            Sql,
            [new SqlParameter("@resource", SqlDbType.NVarChar, 255) { Value = resource }, new SqlParameter("@timeout", (int)LockTimeout.TotalMilliseconds), result],
            cancellationToken).ConfigureAwait(false);

        // 0 granted, 1 granted after waiting; negative: timeout, cancelled, deadlock victim or error.
        if ((int)result.Value < 0)
        {
            throw new SlotUnavailableException(SlotUnavailableReasons.Busy);
        }
    }
}
