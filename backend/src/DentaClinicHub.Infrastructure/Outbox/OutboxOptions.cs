namespace DentaClinicHub.Infrastructure.Outbox;

public sealed class OutboxOptions
{
    public const string Section = "Outbox";

    /// <summary>Pause between polls when there was nothing to do.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    public int BatchSize { get; set; } = 20;

    /// <summary>How long a claimed message belongs to this Worker. After that another Worker may retry it.</summary>
    public TimeSpan LockDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Processed messages and their deliveries are deleted after this time.</summary>
    public TimeSpan ProcessedRetention { get; set; } = TimeSpan.FromDays(30);
}
