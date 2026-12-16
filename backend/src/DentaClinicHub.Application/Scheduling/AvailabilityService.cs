using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Scheduling;

/// <summary>Free start times of a branch for the reception's booking form (spec 12, task 3.7).</summary>
public sealed class AvailabilityService(IAppDbContext db, TimeProvider clock)
{
    public const int MaxDays = 31;
    public const int MaxLimit = 50;
    private static readonly int[] Steps = [15, 30];

    /// <param name="from">First local date of the branch; today when not given.</param>
    public async Task<FreeSlotsResponse> FindAsync(
        Guid branchId,
        IReadOnlyCollection<Guid> serviceIds,
        Guid? doctorId,
        Guid? chairId,
        int? durationMinutes,
        DateOnly? from,
        int days,
        int step,
        int limit,
        CancellationToken cancellationToken)
    {
        if (days is < 1 or > MaxDays)
        {
            throw new DomainValidationException("days", ValidationCodes.Invalid, $"1–{MaxDays} days.");
        }

        if (!Steps.Contains(step))
        {
            throw new DomainValidationException("step", ValidationCodes.Invalid, "The step is 15 or 30 minutes.");
        }

        if (limit is < 1 or > MaxLimit)
        {
            throw new DomainValidationException("limit", ValidationCodes.Invalid, $"1–{MaxLimit} slots.");
        }

        if (durationMinutes is not null && (durationMinutes < 5 || durationMinutes > 720 || durationMinutes % 5 != 0))
        {
            throw new DomainValidationException("durationMinutes", ValidationCodes.Invalid, "5–720 minutes in 5-minute steps.");
        }

        if (serviceIds.Count == 0 && durationMinutes is null)
        {
            throw new DomainValidationException("durationMinutes", ValidationCodes.Required, "Choose a service or enter the duration.");
        }

        var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == branchId && !b.IsArchived, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(branch.TimeZoneId);
        var now = clock.GetUtcNow();
        var first = from ?? DateOnly.FromDateTime(BranchClock.ToLocal(now, zone));

        var doctors = await BranchResources.DoctorsAsync(db, branchId, cancellationToken).ConfigureAwait(false);
        if (doctorId is { } wanted)
        {
            doctors = [.. doctors.Where(d => d.DoctorId == wanted)];
            if (doctors.Count == 0)
            {
                throw new DomainValidationException("doctorId", ValidationCodes.NotAssigned, "The doctor does not work in this branch.");
            }
        }

        var chairs = await BranchResources.ChairsAsync(db, branchId, cancellationToken).ConfigureAwait(false);
        if (chairId is { } chosen)
        {
            chairs = [.. chairs.Where(c => c.ChairId == chosen)];
            if (chairs.Count == 0)
            {
                throw new DomainValidationException("chairId", ValidationCodes.Invalid, "Unknown chair of this branch, or archived.");
            }
        }

        var lengths = await LengthsAsync(serviceIds, doctors.Select(d => d.DoctorId).ToList(), durationMinutes, cancellationToken).ConfigureAwait(false);
        if (doctorId is not null && lengths.Count == 0)
        {
            throw new DomainValidationException("serviceIds", ValidationCodes.NotProvided, "The doctor does not provide this service.");
        }

        var doctorIds = lengths.Keys.ToList();
        var chairIds = chairs.Select(c => c.ChairId).ToList();
        var fromUtc = BranchClock.ToUtc(first, TimeOnly.MinValue, zone);
        var toUtc = BranchClock.ToUtc(first.AddDays(days), TimeOnly.MinValue, zone);

        var last = first.AddDays(days - 1);
        var closed = await db.ClosureDays.AsNoTracking()
            .Where(c => c.Date >= first && c.Date <= last && (c.BranchId == null || c.BranchId == branchId))
            .Select(c => c.Date).ToListAsync(cancellationToken).ConfigureAwait(false);
        var shifts = await db.DoctorShifts.AsNoTracking()
            .Where(s => s.BranchId == branchId && doctorIds.Contains(s.MembershipId))
            .Select(s => new { s.MembershipId, s.Day, s.Start, s.End })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // A doctor is busy with a visit in any branch; a chair only with visits in it.
        var blocking = Appointment.BlockingStatuses;
        var visits = await db.Appointments.AsNoTracking()
            .Where(a => blocking.Contains(a.Status) && a.StartAtUtc < toUtc && a.EndAtUtc > fromUtc
                        && (doctorIds.Contains(a.DoctorId) || chairIds.Contains(a.ChairId)))
            .Select(a => new { a.DoctorId, a.ChairId, a.StartAtUtc, a.EndAtUtc })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var absences = await db.DoctorScheduleExceptions.AsNoTracking()
            .Where(e => doctorIds.Contains(e.MembershipId) && e.StartAtUtc < toUtc && e.EndAtUtc > fromUtc)
            .Select(e => new { e.MembershipId, e.StartAtUtc, e.EndAtUtc })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var busy = new Dictionary<Guid, List<BusyInterval>>();
        void Add(Guid id, DateTimeOffset start, DateTimeOffset end)
        {
            if (!busy.TryGetValue(id, out var list))
            {
                busy[id] = list = [];
            }

            list.Add(new BusyInterval(start, end));
        }

        foreach (var v in visits)
        {
            Add(v.DoctorId, v.StartAtUtc, v.EndAtUtc);
            Add(v.ChairId, v.StartAtUtc, v.EndAtUtc);
        }

        foreach (var a in absences)
        {
            Add(a.MembershipId, a.StartAtUtc, a.EndAtUtc);
        }

        var candidates = doctors.Where(d => lengths.ContainsKey(d.DoctorId))
            .Select(d => new SlotDoctor(d.DoctorId, lengths[d.DoctorId], [.. shifts.Where(s => s.MembershipId == d.DoctorId).Select(s => (s.Day, s.Start, s.End))]))
            .ToList();
        var slots = FreeSlots.Find(first, days, zone, closed.ToHashSet(), branch.OpeningHours.ToList(), candidates, chairIds, busy, now, step, limit);

        var doctorNames = doctors.ToDictionary(d => d.DoctorId, d => d.Name);
        var chairNames = chairs.ToDictionary(c => c.ChairId, c => c.Name);
        return new FreeSlotsResponse([.. slots.Select(s => new FreeSlotDto(s.StartAtUtc, s.EndAtUtc, s.DoctorId, doctorNames[s.DoctorId], s.ChairId, chairNames[s.ChairId]))]);
    }

    /// <summary>Visit length per doctor who provides every service (their own duration, else the service's); the explicit length wins.</summary>
    private async Task<Dictionary<Guid, int>> LengthsAsync(IReadOnlyCollection<Guid> serviceIds, List<Guid> doctorIds, int? durationMinutes, CancellationToken ct)
    {
        var services = await db.Services.AsNoTracking().Include(s => s.Doctors)
            .Where(s => serviceIds.Contains(s.Id)).ToListAsync(ct).ConfigureAwait(false);
        if (services.Count != serviceIds.Distinct().Count() || services.Any(s => s.IsArchived))
        {
            throw new DomainValidationException("serviceIds", ValidationCodes.Invalid, "Unknown or archived service.");
        }

        var lengths = new Dictionary<Guid, int>();
        foreach (var doctor in doctorIds)
        {
            var total = 0;
            var provides = true;
            foreach (var service in services)
            {
                var own = service.Doctors.FirstOrDefault(d => d.MembershipId == doctor);
                if (service.Doctors.Count > 0 && own is null)
                {
                    provides = false;
                    break;
                }

                total += own?.DurationMinutes ?? service.DurationMinutes;
            }

            if (provides)
            {
                lengths[doctor] = durationMinutes ?? total;
            }
        }

        return lengths;
    }
}
