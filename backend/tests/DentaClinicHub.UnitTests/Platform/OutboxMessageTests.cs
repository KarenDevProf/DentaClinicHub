using DentaClinicHub.Domain.Platform;

namespace DentaClinicHub.UnitTests.Platform;

public sealed class OutboxMessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Failures_back_off_exponentially_up_to_an_hour()
    {
        var message = new OutboxMessage(null, "test.event", "{}", Now);

        var delays = new List<TimeSpan>();
        for (var i = 0; i < 9; i++)
        {
            message.MarkFailed("boom", Now);
            delays.Add(message.NextAttemptAtUtc!.Value - Now);
        }

        Assert.Equal(
            [30, 60, 120, 240, 480, 960, 1920, 3600, 3600],
            delays.Select(d => (int)d.TotalSeconds));
        Assert.Equal(9, message.Attempts);
        Assert.False(message.IsDead);
    }

    [Fact]
    public void After_max_attempts_the_message_is_dead_until_a_person_looks_at_it()
    {
        var message = new OutboxMessage(null, "test.event", "{}", Now);
        for (var i = 0; i < OutboxMessage.MaxAttempts; i++)
        {
            message.MarkFailed("boom", Now);
        }

        Assert.True(message.IsDead);
        Assert.Null(message.ProcessedAtUtc);
    }

    [Fact]
    public void Long_errors_are_cut_and_processing_clears_the_lease()
    {
        var message = new OutboxMessage(Guid.CreateVersion7(), "test.event", "{}", Now);
        message.MarkFailed(new string('x', 5000), Now);
        Assert.Equal(2000, message.LastError!.Length);

        message.MarkProcessed(Now.AddMinutes(1));
        Assert.Equal(Now.AddMinutes(1), message.ProcessedAtUtc);
        Assert.Null(message.LockedUntilUtc);
        Assert.False(message.IsDead);
    }
}
