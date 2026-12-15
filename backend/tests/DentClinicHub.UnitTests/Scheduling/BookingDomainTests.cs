using DentClinicHub.Domain;
using DentClinicHub.Domain.Clinics;
using DentClinicHub.Domain.Scheduling;

namespace DentClinicHub.UnitTests.Scheduling;

/// <summary>Task 3.3: the visit's own rules and the wall-clock rules of the booking service.</summary>
public class BookingDomainTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 1, 6, 0, 0, TimeSpan.Zero);
    private static readonly OpeningInterval[] Open =
    [
        new(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(13, 0)),
        new(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
    ];

    private static readonly (DayOfWeek, TimeOnly, TimeOnly)[] Shift = [(DayOfWeek.Monday, new TimeOnly(10, 0), new TimeOnly(18, 0))];

    private static DateTime Monday(int hour, int minute = 0) => new(2027, 3, 1, hour, minute, 0, DateTimeKind.Unspecified);

    [Theory]
    [InlineData(10, 0, 11, 0, null)]
    [InlineData(12, 0, 13, 0, null)] // ends exactly at closing: half-open
    [InlineData(12, 30, 13, 30, SlotUnavailableReasons.OutsideOpeningHours)] // spans the lunch break
    [InlineData(8, 30, 9, 30, SlotUnavailableReasons.OutsideOpeningHours)]
    [InlineData(9, 0, 10, 0, SlotUnavailableReasons.OutsideShift)] // branch open, doctor starts at 10
    [InlineData(17, 0, 18, 0, null)]
    public void A_visit_fits_one_opening_period_and_the_doctors_shift(int sh, int sm, int eh, int em, string? reason) =>
        Assert.Equal(reason, WorkingTime.Check(Monday(sh, sm), Monday(eh, em), false, Open, Shift));

    [Fact]
    public void A_closed_day_or_a_visit_past_midnight_does_not_fit()
    {
        Assert.Equal(SlotUnavailableReasons.ClosedDay, WorkingTime.Check(Monday(10), Monday(11), true, Open, Shift));
        Assert.Equal(SlotUnavailableReasons.OutsideOpeningHours, WorkingTime.Check(Monday(23), Monday(23).AddHours(2), false, Open, Shift));
        Assert.Equal(SlotUnavailableReasons.OutsideOpeningHours, WorkingTime.Check(Monday(10).AddDays(1), Monday(11).AddDays(1), false, Open, Shift));
    }

    [Theory]
    [InlineData(0, 60, 60, 60, false)] // back to back
    [InlineData(0, 60, 59, 60, true)]
    [InlineData(30, 30, 0, 120, true)] // inside
    [InlineData(0, 30, -30, 30, false)]
    public void Intervals_are_half_open(int start, int length, int otherStart, int otherLength, bool overlaps) =>
        Assert.Equal(overlaps, Appointment.Overlaps(
            Start.AddMinutes(start), Start.AddMinutes(start + length), Start.AddMinutes(otherStart), Start.AddMinutes(otherStart + otherLength)));

    [Fact]
    public void A_visit_is_utc_on_five_minute_steps_and_at_most_twelve_hours()
    {
        Appointment.Validate(Start, Start.AddMinutes(45));
        Assert.Equal("startAtUtc", Assert.Throws<DomainValidationException>(() => Appointment.Validate(Start.AddMinutes(3), Start.AddMinutes(63))).Field);
        Assert.Equal("startAtUtc", Assert.Throws<DomainValidationException>(() =>
            Appointment.Validate(Start.ToOffset(TimeSpan.FromHours(4)), Start.AddMinutes(30))).Field);
        Assert.Equal("durationMinutes", Assert.Throws<DomainValidationException>(() => Appointment.Validate(Start, Start)).Field);
        Assert.Equal("durationMinutes", Assert.Throws<DomainValidationException>(() => Appointment.Validate(Start, Start.AddMinutes(32))).Field);
        Assert.Equal("durationMinutes", Assert.Throws<DomainValidationException>(() => Appointment.Validate(Start, Start.AddHours(13))).Field);
    }

    [Fact]
    public void A_new_visit_is_scheduled_with_its_services_in_order()
    {
        var visit = new Appointment(Guid.CreateVersion7(), new AppointmentSlot(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Start, Start.AddMinutes(90)),
            Guid.CreateVersion7(), BookingSource.Reception, " Toothache ", null, null, Start.AddDays(-1));
        var first = Guid.CreateVersion7();
        visit.AddService(first, 30);
        visit.AddService(Guid.CreateVersion7(), 60);

        Assert.Equal(AppointmentStatus.Scheduled, visit.Status);
        Assert.Equal("Toothache", visit.Reason);
        Assert.Equal([first], visit.Services.Where(s => s.SortOrder == 0).Select(s => s.ServiceId));
        Assert.Contains(AppointmentStatus.Completed, Appointment.BlockingStatuses);
        Assert.DoesNotContain(AppointmentStatus.Cancelled, Appointment.BlockingStatuses);
        Assert.DoesNotContain(AppointmentStatus.NoShow, Appointment.BlockingStatuses);
    }
}
