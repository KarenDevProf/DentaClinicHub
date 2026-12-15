using DentClinicHub.Application.Common;
using DentClinicHub.Contracts.Scheduling;
using DentClinicHub.Domain;
using Microsoft.EntityFrameworkCore;

namespace DentClinicHub.Application.Scheduling;

/// <summary>The calendar grid of a branch (task 3.5): resources, open hours, doctors' hours and absences in UTC.</summary>
public sealed class CalendarService(IAppDbContext db)
{
    public const int MaxDays = 7;

    public async Task<CalendarResponse> GetAsync(Guid branchId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to < from || to.DayNumber - from.DayNumber >= MaxDays)
        {
            throw new DomainValidationException("to", ValidationCodes.Invalid, $"The range must be 1–{MaxDays} days.");
        }

        var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == branchId && !b.IsArchived, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(branch.TimeZoneId);
        var doctors = await BranchResources.DoctorsAsync(db, branchId, cancellationToken).ConfigureAwait(false);
        var chairs = await BranchResources.ChairsAsync(db, branchId, cancellationToken).ConfigureAwait(false);
        var doctorIds = doctors.Select(d => d.DoctorId).ToList();

        var closed = await db.ClosureDays.AsNoTracking()
            .Where(c => c.Date >= from && c.Date <= to && (c.BranchId == null || c.BranchId == branchId))
            .OrderBy(c => c.Date).ToListAsync(cancellationToken).ConfigureAwait(false);
        var closedDates = closed.Select(c => c.Date).ToHashSet();
        var shifts = await db.DoctorShifts.AsNoTracking()
            .Where(s => s.BranchId == branchId && doctorIds.Contains(s.MembershipId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var open = new List<TimeIntervalDto>();
        var hours = new List<DoctorIntervalDto>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            if (closedDates.Contains(date))
            {
                continue;
            }

            var day = date.DayOfWeek;
            open.AddRange(branch.OpeningHours.Where(i => i.Day == day)
                .Select(i => new TimeIntervalDto(ToUtc(date, i.Start, zone), ToUtc(date, i.End, zone))));
            hours.AddRange(shifts.Where(s => s.Day == day).OrderBy(s => s.Start)
                .Select(s => new DoctorIntervalDto(s.MembershipId, ToUtc(date, s.Start, zone), ToUtc(date, s.End, zone))));
        }

        var fromUtc = ToUtc(from, TimeOnly.MinValue, zone);
        var toUtc = ToUtc(to.AddDays(1), TimeOnly.MinValue, zone);
        var absences = await db.DoctorScheduleExceptions.AsNoTracking()
            .Where(e => doctorIds.Contains(e.MembershipId) && e.StartAtUtc < toUtc && e.EndAtUtc > fromUtc)
            .OrderBy(e => e.StartAtUtc)
            .Select(e => new { e.MembershipId, e.StartAtUtc, e.EndAtUtc, e.Kind })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new CalendarResponse(
            branch.TimeZoneId,
            chairs,
            doctors,
            open,
            hours,
            [.. absences.Select(a => new DoctorAbsenceDto(a.MembershipId, a.StartAtUtc, a.EndAtUtc, a.Kind.ToString()))],
            [.. closed.Select(c => new ClosedDayDto(c.Date, c.Name))]);
    }

    /// <summary>Wall-clock time of a branch to UTC. A time skipped by a clock change moves forward by the gap.</summary>
    private static DateTimeOffset ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
