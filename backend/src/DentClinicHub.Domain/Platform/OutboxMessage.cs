namespace DentClinicHub.Domain.Platform;

/// <summary>
/// Transactional outbox record: written in the same transaction as the business change, published by the Worker
/// (phase 3). Payload must not contain medical data or personal data beyond ids.
/// </summary>
public sealed class OutboxMessage
{
    public const int TypeMaxLength = 200;

    private OutboxMessage()
    {
        Type = string.Empty;
        Payload = string.Empty;
    }

    public OutboxMessage(Guid? tenantId, string type, string payload, DateTimeOffset occurredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentNullException.ThrowIfNull(payload);

        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        Type = type;
        Payload = payload;
        OccurredAtUtc = occurredAtUtc;
    }

    public Guid Id { get; private set; }

    /// <summary>Tenant scope of the event; null for platform events. Handlers run with this tenant's context.</summary>
    public Guid? TenantId { get; private set; }

    public string Type { get; private set; }

    public string Payload { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public DateTimeOffset? ProcessedAtUtc { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public void MarkProcessed(DateTimeOffset nowUtc) => ProcessedAtUtc = nowUtc;

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error.Length > 2000 ? error[..2000] : error;
    }
}
