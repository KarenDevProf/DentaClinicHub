namespace DentaClinicHub.Domain.Clinics;

/// <summary>
/// One open period of a branch on a day of the week, in the branch's local time (wall clock), half-open [start, end).
/// A break is the gap between two intervals of the same day. A day without intervals is closed.
/// Instants (appointments) are stored in UTC; recurring hours are local because they follow the clock across DST.
/// </summary>
public sealed record OpeningInterval(DayOfWeek Day, TimeOnly Start, TimeOnly End)
{
    public const int MaxPerDay = 4;

    /// <summary>Validates and orders a weekly schedule: start before end, no overlaps, at most four periods a day.</summary>
    public static IReadOnlyList<OpeningInterval> Normalize(IEnumerable<OpeningInterval>? intervals)
    {
        var ordered = (intervals ?? []).OrderBy(i => i.Day).ThenBy(i => i.Start).ToList();
        foreach (var day in ordered.GroupBy(i => i.Day))
        {
            if (!Enum.IsDefined(day.Key))
            {
                throw new DomainValidationException("openingHours", ValidationCodes.Invalid, "Unknown day of week.");
            }

            if (day.Count() > MaxPerDay)
            {
                throw new DomainValidationException("openingHours", ValidationCodes.Invalid, $"At most {MaxPerDay} periods per day.");
            }

            OpeningInterval? previous = null;
            foreach (var interval in day)
            {
                if (interval.Start >= interval.End)
                {
                    throw new DomainValidationException("openingHours", ValidationCodes.Invalid, "A period must start before it ends.");
                }

                if (previous is not null && interval.Start < previous.End)
                {
                    throw new DomainValidationException("openingHours", ValidationCodes.Overlap, "Periods of one day must not overlap.");
                }

                previous = interval;
            }
        }

        return ordered;
    }
}
