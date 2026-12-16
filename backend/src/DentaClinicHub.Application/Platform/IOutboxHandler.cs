namespace DentaClinicHub.Application.Platform;

/// <summary>
/// Reacts to one type of outbox message in the Worker (ADR 0018). Delivery is at least once: a handler must be
/// idempotent, because a crash between its work and the delivery record means it runs again for the same message.
/// The handler runs in its own DI scope with the message's tenant set (<see cref="Common.ITenantContext.UseTenant"/>).
/// </summary>
public interface IOutboxHandler
{
    /// <summary>The outbox message type this handler reacts to, e.g. "tenancy.tenant-created".</summary>
    string MessageType { get; }

    /// <summary>Stable name stored in the delivery record. Renaming it makes the handler run again for retried messages.</summary>
    string Name { get; }

    Task HandleAsync(OutboxEnvelope message, CancellationToken cancellationToken);
}

/// <summary>What a handler sees of an outbox message. The payload holds ids only, never medical or personal data.</summary>
public sealed record OutboxEnvelope(Guid Id, Guid? TenantId, string Type, string Payload, DateTimeOffset OccurredAtUtc, int Attempt);
