using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Staff;

/// <summary>
/// A recurring weekly work period of a doctor in one branch (DoctorSchedule in spec section 07), in the branch's local
/// time, half-open [start, end). Like opening hours, it follows the wall clock; appointments stay in UTC.
/// </summary>
public sealed class DoctorShift : Entity, ITenantOwned, IAuditable
{
    public const int MaxPerDay = 4;

    private DoctorShift()
    {
    }

    public DoctorShift(Guid tenantId, Guid membershipId, Guid branchId, DayOfWeek day, TimeOnly start, TimeOnly end)
    {
        TenantId = tenantId;
        MembershipId = membershipId;
        BranchId = branchId;
        Day = day;
        Start = start;
        End = end;
    }

    public Guid TenantId { get; private set; }

    public Guid MembershipId { get; private set; }

    public Guid BranchId { get; private set; }

    public DayOfWeek Day { get; private set; }

    public TimeOnly Start { get; private set; }

    public TimeOnly End { get; private set; }

    /// <summary>
    /// Checks a whole week of one doctor: known day, start before end, at most four periods a day, no overlap between any
    /// two periods of a day (a doctor is in one branch at a time), each inside its branch's opening hours of that day
    /// (between the first opening and the last closing; breaks are subtracted later by the calendar).
    /// </summary>
    public static void ValidateWeek(IReadOnlyCollection<DoctorShift> shifts, Func<Guid, IReadOnlyList<OpeningInterval>> openingHoursOf)
    {
        ArgumentNullException.ThrowIfNull(shifts);
        ArgumentNullException.ThrowIfNull(openingHoursOf);

        foreach (var day in shifts.GroupBy(s => s.Day))
        {
            if (!Enum.IsDefined(day.Key))
            {
                throw new DomainValidationException("shifts", ValidationCodes.Invalid, "Unknown day of week.");
            }

            if (day.Count() > MaxPerDay)
            {
                throw new DomainValidationException("shifts", ValidationCodes.Invalid, $"At most {MaxPerDay} periods per day.");
            }

            DoctorShift? previous = null;
            foreach (var shift in day.OrderBy(s => s.Start))
            {
                if (shift.Start >= shift.End)
                {
                    throw new DomainValidationException("shifts", ValidationCodes.Invalid, "A period must start before it ends.");
                }

                if (previous is not null && shift.Start < previous.End)
                {
                    throw new DomainValidationException("shifts", ValidationCodes.Overlap, "Periods of one day must not overlap, even in different branches.");
                }

                var open = openingHoursOf(shift.BranchId).Where(h => h.Day == shift.Day).ToList();
                if (open.Count == 0 || shift.Start < open.Min(h => h.Start) || shift.End > open.Max(h => h.End))
                {
                    throw new DomainValidationException("shifts", ValidationCodes.OutsideOpeningHours, "A period must be within the branch's opening hours.");
                }

                previous = shift;
            }
        }
    }
}
