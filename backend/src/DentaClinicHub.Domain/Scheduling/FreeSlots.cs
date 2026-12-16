using DentaClinicHub.Domain.Clinics;

namespace DentaClinicHub.Domain.Scheduling;

/// <summary>A doctor who can do the requested work, with the length it takes them and their weekly shifts in the branch.</summary>
public sealed record SlotDoctor(Guid DoctorId, int DurationMinutes, IReadOnlyList<(DayOfWeek Day, TimeOnly Start, TimeOnly End)> Shifts);

public readonly record struct BusyInterval(DateTimeOffset Start, DateTimeOffset End)
{
    public bool Overlaps(DateTimeOffset start, DateTimeOffset end) => Start < end && End > start;
}

public sealed record FreeSlot(DateTimeOffset StartAtUtc, DateTimeOffset EndAtUtc, Guid DoctorId, Guid ChairId);

/// <summary>
/// Availability for reception (spec 12, task 3.7). Start times on a fixed step inside the intersection of the branch's
/// opening hours and the doctor's shift; the whole visit must fit one such period, the doctor must be free (no visit
/// anywhere, no absence) and one chair of the branch must be free. Same rules as the booking engine, which still
/// decides at booking time: this is a suggestion, not a hold.
/// </summary>
public static class FreeSlots
{
    public static IReadOnlyList<FreeSlot> Find(
        DateOnly from,
        int days,
        TimeZoneInfo zone,
        IReadOnlySet<DateOnly> closedDates,
        IReadOnlyList<OpeningInterval> openingHours,
        IReadOnlyList<SlotDoctor> doctors,
        IReadOnlyList<Guid> chairs,
        IReadOnlyDictionary<Guid, List<BusyInterval>> busy,
        DateTimeOffset notBefore,
        int stepMinutes,
        int limit)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(closedDates);
        ArgumentNullException.ThrowIfNull(openingHours);
        ArgumentNullException.ThrowIfNull(doctors);
        ArgumentNullException.ThrowIfNull(chairs);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentOutOfRangeException.ThrowIfLessThan(stepMinutes, 5);

        var result = new List<FreeSlot>();
        for (var date = from; date < from.AddDays(days) && result.Count < limit; date = date.AddDays(1))
        {
            if (closedDates.Contains(date))
            {
                continue;
            }

            var day = new List<(FreeSlot Slot, int Order)>();
            for (var order = 0; order < doctors.Count; order++)
            {
                foreach (var slot in DoctorDay(date, zone, openingHours, doctors[order], chairs, busy, notBefore, stepMinutes))
                {
                    day.Add((slot, order));
                }
            }

            result.AddRange(day.OrderBy(s => s.Slot.StartAtUtc).ThenBy(s => s.Order).Select(s => s.Slot).Take(limit - result.Count));
        }

        return result;
    }

    private static IEnumerable<FreeSlot> DoctorDay(
        DateOnly date,
        TimeZoneInfo zone,
        IReadOnlyList<OpeningInterval> openingHours,
        SlotDoctor doctor,
        IReadOnlyList<Guid> chairs,
        IReadOnlyDictionary<Guid, List<BusyInterval>> busy,
        DateTimeOffset notBefore,
        int step)
    {
        var weekday = date.DayOfWeek;
        var length = TimeSpan.FromMinutes(doctor.DurationMinutes);
        var doctorBusy = busy.GetValueOrDefault(doctor.DoctorId) ?? [];
        foreach (var shift in doctor.Shifts.Where(s => s.Day == weekday))
        {
            foreach (var open in openingHours.Where(o => o.Day == weekday))
            {
                var start = shift.Start > open.Start ? shift.Start : open.Start;
                var end = shift.End < open.End ? shift.End : open.End;

                // Start times on the step counted from midnight (09:00, 09:15…), not from the period start.
                var minutes = (int)Math.Ceiling(start.ToTimeSpan().TotalMinutes / step) * step;
                for (; minutes + doctor.DurationMinutes <= end.ToTimeSpan().TotalMinutes; minutes += step)
                {
                    var startUtc = BranchClock.ToUtc(date, TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes)), zone);
                    var endUtc = startUtc + length;
                    if (startUtc < notBefore || doctorBusy.Any(b => b.Overlaps(startUtc, endUtc)))
                    {
                        continue;
                    }

                    foreach (var chair in chairs)
                    {
                        if (!(busy.GetValueOrDefault(chair) ?? []).Any(b => b.Overlaps(startUtc, endUtc)))
                        {
                            yield return new FreeSlot(startUtc, endUtc, doctor.DoctorId, chair);
                            break;
                        }
                    }
                }
            }
        }
    }
}
