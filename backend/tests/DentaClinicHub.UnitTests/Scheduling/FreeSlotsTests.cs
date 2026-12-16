using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Scheduling;

namespace DentaClinicHub.UnitTests.Scheduling;

public sealed class FreeSlotsTests
{
    private static readonly TimeZoneInfo Yerevan = TimeZoneInfo.FindSystemTimeZoneById("Asia/Yerevan");
    private static readonly DateOnly Monday = new(2027, 3, 1);
    private static readonly Guid Doctor = Guid.NewGuid();
    private static readonly Guid OtherDoctor = Guid.NewGuid();
    private static readonly Guid Chair1 = Guid.NewGuid();
    private static readonly Guid Chair2 = Guid.NewGuid();

    // Open 09:00–13:00 and 14:00–18:00 on Monday; the doctor works 10:00–17:00.
    private static readonly OpeningInterval[] Open =
    [
        new(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(13, 0)),
        new(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
    ];

    private static DateTimeOffset At(int hour, int minute, int plusDays = 0) => BranchClock.ToUtc(Monday.AddDays(plusDays), new TimeOnly(hour, minute), Yerevan);

    private static SlotDoctor DoctorFor(int minutes, Guid? id = null, int from = 10, int to = 17) =>
        new(id ?? Doctor, minutes, [(DayOfWeek.Monday, new TimeOnly(from, 0), new TimeOnly(to, 0))]);

    private static IReadOnlyList<FreeSlot> Find(
        IReadOnlyList<SlotDoctor> doctors,
        Dictionary<Guid, List<BusyInterval>>? busy = null,
        int step = 30,
        int limit = 50,
        IReadOnlyList<Guid>? chairs = null,
        HashSet<DateOnly>? closed = null,
        DateTimeOffset? notBefore = null) =>
        FreeSlots.Find(Monday, 7, Yerevan, closed ?? [], Open, doctors, chairs ?? [Chair1, Chair2], busy ?? [], notBefore ?? At(0, 0), step, limit);

    [Fact]
    public void Starts_on_the_step_inside_shift_and_opening_hours_and_never_across_the_break()
    {
        var slots = Find([DoctorFor(60)]);

        Assert.Equal(
            [At(10, 0), At(10, 30), At(11, 0), At(11, 30), At(12, 0), At(14, 0), At(14, 30), At(15, 0), At(15, 30), At(16, 0)],
            slots.Select(s => s.StartAtUtc));
        Assert.All(slots, s => Assert.Equal(TimeSpan.FromMinutes(60), s.EndAtUtc - s.StartAtUtc));
        Assert.All(slots, s => Assert.Equal(Chair1, s.ChairId));
    }

    [Fact]
    public void A_gap_shorter_than_the_visit_is_skipped_and_the_step_is_not_the_duration()
    {
        // Busy 10:00–11:00 and 11:30–13:00: the 30-minute gap at 11:00 cannot hold a 60-minute visit.
        var busy = new Dictionary<Guid, List<BusyInterval>>
        {
            [Doctor] = [new(At(10, 0), At(11, 0)), new(At(11, 30), At(13, 0))],
        };

        Assert.Equal(At(14, 0), Find([DoctorFor(60)], busy, step: 15)[0].StartAtUtc);
        Assert.Equal(At(11, 0), Find([DoctorFor(30)], busy, step: 15)[0].StartAtUtc);
        Assert.Equal(At(11, 15), Find([DoctorFor(15)], busy, step: 15)[1].StartAtUtc);
    }

    [Fact]
    public void Takes_the_next_free_chair_and_skips_times_when_all_chairs_are_taken()
    {
        var busy = new Dictionary<Guid, List<BusyInterval>>
        {
            [Chair1] = [new(At(10, 0), At(11, 0))],
            [Chair2] = [new(At(10, 0), At(10, 30))],
        };

        var slots = Find([DoctorFor(30)], busy);

        Assert.Equal((At(10, 30), Chair2), (slots[0].StartAtUtc, slots[0].ChairId));
        Assert.Equal((At(11, 0), Chair1), (slots[1].StartAtUtc, slots[1].ChairId));
        Assert.DoesNotContain(Find([DoctorFor(30)], busy, chairs: [Chair1]), s => s.StartAtUtc < At(11, 0));
    }

    [Fact]
    public void Orders_by_time_then_doctor_skips_closed_days_and_the_past_and_stops_at_the_limit()
    {
        var doctors = new[] { DoctorFor(30), DoctorFor(30, OtherDoctor, from: 9, to: 12) };

        var slots = Find(doctors, notBefore: At(10, 15), limit: 3);

        Assert.Equal([(At(10, 30), Doctor), (At(10, 30), OtherDoctor), (At(11, 0), Doctor)], slots.Select(s => (s.StartAtUtc, s.DoctorId)));
        Assert.Empty(Find(doctors, closed: [Monday]));
    }

    [Fact]
    public void The_next_week_is_searched_when_this_one_is_full()
    {
        var busy = new Dictionary<Guid, List<BusyInterval>> { [Doctor] = [new(At(0, 0), At(23, 0))] };

        var slots = FreeSlots.Find(Monday, 8, Yerevan, new HashSet<DateOnly>(), Open, [DoctorFor(30)], [Chair1], busy, At(0, 0), 30, 1);

        Assert.Equal(At(10, 0, 7), Assert.Single(slots).StartAtUtc);
    }
}
