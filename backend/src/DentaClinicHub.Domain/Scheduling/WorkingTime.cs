using DentaClinicHub.Domain.Clinics;

namespace DentaClinicHub.Domain.Scheduling;

/// <summary>
/// Whether a visit fits the clinic's wall-clock rules: the branch is open and the doctor works for the whole visit.
/// Times are local to the branch. A visit stays within one day and one period: it cannot span a lunch break.
/// </summary>
public static class WorkingTime
{
    /// <returns>Null when the visit fits, otherwise a <see cref="SlotUnavailableReasons"/> value.</returns>
    public static string? Check(
        DateTime localStart,
        DateTime localEnd,
        bool closedDay,
        IEnumerable<OpeningInterval> openingHours,
        IEnumerable<(DayOfWeek Day, TimeOnly Start, TimeOnly End)> doctorShifts)
    {
        ArgumentNullException.ThrowIfNull(openingHours);
        ArgumentNullException.ThrowIfNull(doctorShifts);
        if (closedDay)
        {
            return SlotUnavailableReasons.ClosedDay;
        }

        if (localEnd.Date != localStart.Date)
        {
            return SlotUnavailableReasons.OutsideOpeningHours;
        }

        var day = localStart.DayOfWeek;
        var start = TimeOnly.FromDateTime(localStart);
        var end = TimeOnly.FromDateTime(localEnd);
        if (!openingHours.Any(i => i.Day == day && i.Start <= start && end <= i.End))
        {
            return SlotUnavailableReasons.OutsideOpeningHours;
        }

        return doctorShifts.Any(s => s.Day == day && s.Start <= start && end <= s.End) ? null : SlotUnavailableReasons.OutsideShift;
    }
}
