using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Platform;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DentaClinicHub.Infrastructure.Outbox;

/// <summary>
/// Delivers outbox messages to their <see cref="IOutboxHandler"/>s (ADR 0018). Several Workers may run: a batch is
/// claimed atomically (UPDLOCK + READPAST, then a lease in LockedUntilUtc), so two Workers never take the same
/// message at the same time. Delivery is at least once; handlers that already succeeded are skipped on a retry.
/// </summary>
public sealed partial class OutboxDispatcher(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<OutboxOptions> options,
    ILogger<OutboxDispatcher> logger)
{
    /// <summary>Claims and processes one batch. Returns the number of messages claimed.</summary>
    public async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        var ids = await ClaimBatchAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in ids)
        {
            await ProcessAsync(id, cancellationToken).ConfigureAwait(false);
        }

        return ids.Count;
    }

    /// <summary>Takes up to BatchSize due messages, oldest first, and leases them to this Worker.</summary>
    public async Task<IReadOnlyList<Guid>> ClaimBatchAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var lockedUntil = now + settings.LockDuration;
        var batch = settings.BatchSize;
        var maxAttempts = OutboxMessage.MaxAttempts;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // OutboxMessages is a platform table (not tenant-owned), so no query filter is bypassed here.
        return await db.Database.SqlQuery<Guid>($"""
            WITH next AS (
                SELECT TOP ({batch}) *
                FROM dbo.OutboxMessages WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE ProcessedAtUtc IS NULL
                  AND Attempts < {maxAttempts}
                  AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= {now})
                  AND (LockedUntilUtc IS NULL OR LockedUntilUtc < {now})
                ORDER BY OccurredAtUtc)
            UPDATE next SET LockedUntilUtc = {lockedUntil}
            OUTPUT inserted.Id AS [Value];
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task ProcessAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.OutboxMessages.SingleOrDefaultAsync(m => m.Id == messageId, cancellationToken).ConfigureAwait(false);
        if (message is null || message.ProcessedAtUtc is not null)
        {
            return;
        }

        var handlerNames = scope.ServiceProvider.GetServices<IOutboxHandler>()
            .Where(h => h.MessageType == message.Type)
            .Select(h => h.Name)
            .ToList();
        var delivered = await db.OutboxDeliveries
            .Where(d => d.MessageId == messageId)
            .Select(d => d.Handler)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (handlerNames.Count == 0)
        {
            LogNoHandlers(logger, message.Type, messageId);
        }

        var envelope = new OutboxEnvelope(message.Id, message.TenantId, message.Type, message.Payload, message.OccurredAtUtc, message.Attempts + 1);
        foreach (var name in handlerNames.Except(delivered, StringComparer.Ordinal))
        {
            try
            {
                await RunHandlerAsync(name, envelope, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                // Only the exception type and message are kept: payloads and handler errors must not carry patient data.
                message.MarkFailed($"{name}: {ex.GetType().Name}: {ex.Message}", clock.GetUtcNow());
                await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
                LogHandlerFailed(logger, ex, name, messageId, message.Attempts, message.IsDead);
                return;
            }

            db.OutboxDeliveries.Add(new OutboxDelivery(messageId, name, clock.GetUtcNow()));
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        }

        message.MarkProcessed(clock.GetUtcNow());
        await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Each handler gets its own scope (and DbContext), so a failed handler leaves no half-saved changes behind.</summary>
    private async Task RunHandlerAsync(string name, OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().First(h => h.Name == name && h.MessageType == envelope.Type);
        using var tenant = envelope.TenantId is { } tenantId
            ? scope.ServiceProvider.GetRequiredService<ITenantContext>().UseTenant(tenantId)
            : null;
        await handler.HandleAsync(envelope, cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "No outbox handlers for {Type}; message {MessageId} marked processed")]
    private static partial void LogNoHandlers(ILogger logger, string type, Guid messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox handler {Handler} failed for message {MessageId} (attempt {Attempts}, dead: {IsDead})")]
    private static partial void LogHandlerFailed(ILogger logger, Exception exception, string handler, Guid messageId, int attempts, bool isDead);
}
