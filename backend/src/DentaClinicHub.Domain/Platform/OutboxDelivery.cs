namespace DentaClinicHub.Domain.Platform;

/// <summary>
/// One handler has done its work for one outbox message. Delivery is at least once; this record lets a retried
/// message skip the handlers that already succeeded, so each handler runs once per message in the normal case.
/// </summary>
public sealed class OutboxDelivery
{
    public const int HandlerMaxLength = 200;

    private OutboxDelivery()
    {
        Handler = string.Empty;
    }

    public OutboxDelivery(Guid messageId, string handler, DateTimeOffset deliveredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(handler);
        MessageId = messageId;
        Handler = handler;
        DeliveredAtUtc = deliveredAtUtc;
    }

    public Guid MessageId { get; private set; }

    public string Handler { get; private set; }

    public DateTimeOffset DeliveredAtUtc { get; private set; }
}
