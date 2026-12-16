namespace DentaClinicHub.Domain.Platform;

/// <summary>
/// Transactional outbox record: written in the same transaction as the business change, published by the Worker
/// (phase 3). Payload must not contain medical data or personal data beyond ids.
/// </summary>
public sealed class OutboxMessage
{
    public const int TypeMaxLength = 200;

    /// <summary>After this many failed attempts a message stays unprocessed for a person to look at (dead letter).</summary>
    public const int MaxAttempts = 10;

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

    /// <summary>Not before this time after a failure (backoff); null for a new message.</summary>
    public DateTimeOffset? NextAttemptAtUtc { get; private set; }

    /// <summary>A Worker that claimed the message owns it until then; another Worker may take it afterwards.</summary>
    public DateTimeOffset? LockedUntilUtc { get; private set; }

    public bool IsDead => ProcessedAtUtc is null && Attempts >= MaxAttempts;

    public void MarkProcessed(DateTimeOffset nowUtc)
    {
        ProcessedAtUtc = nowUtc;
        LockedUntilUtc = null;
    }

    /// <summary>Retries later: 30 s, 1, 2, 4… minutes, at most an hour apart.</summary>
    public void MarkFailed(string error, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(error);
        Attempts++;
        LastError = error.Length > 2000 ? error[..2000] : error;
        LockedUntilUtc = null;
        var delay = TimeSpan.FromSeconds(30 * Math.Pow(2, Math.Min(Attempts - 1, 7)));
        NextAttemptAtUtc = nowUtc + (delay > TimeSpan.FromHours(1) ? TimeSpan.FromHours(1) : delay);
    }
}
