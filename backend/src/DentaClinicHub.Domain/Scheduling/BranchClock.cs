namespace DentaClinicHub.Domain.Scheduling;

/// <summary>Wall-clock time of a branch to UTC and back (the database keeps UTC, the clinic thinks in its own clock).</summary>
public static class BranchClock
{
    /// <summary>A time skipped by a clock change moves forward to the first valid half hour.</summary>
    public static DateTimeOffset ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }

    public static DateTime ToLocal(DateTimeOffset utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(utc, zone).DateTime;
}
