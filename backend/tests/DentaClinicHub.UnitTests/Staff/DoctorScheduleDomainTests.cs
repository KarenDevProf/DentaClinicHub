using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Staff;

namespace DentaClinicHub.UnitTests.Staff;

public class DoctorScheduleDomainTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Doctor = Guid.CreateVersion7();
    private static readonly Guid Kentron = Guid.CreateVersion7();
    private static readonly Guid Arabkir = Guid.CreateVersion7();

    // Both branches: Monday 09–13 and 14–19.
    private static IReadOnlyList<OpeningInterval> Hours(Guid branchId) =>
    [
        new(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(13, 0)),
        new(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(19, 0)),
    ];

    private static DoctorShift Shift(Guid branch, DayOfWeek day, int from, int to) =>
        new(Tenant, Doctor, branch, day, new TimeOnly(from, 0), new TimeOnly(to, 0));

    [Fact]
    public void Shifts_in_two_branches_one_after_another_are_fine_even_across_the_lunch_break()
    {
        DoctorShift.ValidateWeek([Shift(Kentron, DayOfWeek.Monday, 9, 15), Shift(Arabkir, DayOfWeek.Monday, 15, 19)], Hours);
    }

    [Theory]
    [InlineData(9, 14, 13, 19, ValidationCodes.Overlap)]
    [InlineData(8, 12, 14, 18, ValidationCodes.OutsideOpeningHours)]
    [InlineData(9, 12, 15, 20, ValidationCodes.OutsideOpeningHours)]
    [InlineData(12, 9, 14, 18, ValidationCodes.Invalid)]
    public void Overlap_outside_hours_and_reversed_periods_are_rejected(int s1, int e1, int s2, int e2, string code)
    {
        var error = Assert.Throws<DomainValidationException>(() =>
            DoctorShift.ValidateWeek([Shift(Kentron, DayOfWeek.Monday, s1, e1), Shift(Arabkir, DayOfWeek.Monday, s2, e2)], Hours));

        Assert.Equal("shifts", error.Field);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public void A_day_when_the_branch_is_closed_takes_no_shift()
    {
        var error = Assert.Throws<DomainValidationException>(() => DoctorShift.ValidateWeek([Shift(Kentron, DayOfWeek.Sunday, 10, 12)], Hours));

        Assert.Equal(ValidationCodes.OutsideOpeningHours, error.Code);
    }

    [Fact]
    public void External_busy_has_no_details_and_periods_must_be_forward_and_shorter_than_a_year()
    {
        var start = new DateTimeOffset(2027, 1, 10, 9, 0, 0, TimeSpan.FromHours(4));

        var item = new DoctorScheduleException(Tenant, Doctor, ScheduleExceptionKind.ExternalBusy, start, start.AddHours(3), "  ");
        Assert.Null(item.Note);
        Assert.Equal(TimeSpan.Zero, item.StartAtUtc.Offset);
        Assert.Equal(5, item.StartAtUtc.Hour);

        Assert.Equal("note", Assert.Throws<DomainValidationException>(() =>
            new DoctorScheduleException(Tenant, Doctor, ScheduleExceptionKind.ExternalBusy, start, start.AddHours(3), "Clinic X")).Field);
        Assert.Equal("end", Assert.Throws<DomainValidationException>(() =>
            new DoctorScheduleException(Tenant, Doctor, ScheduleExceptionKind.Vacation, start, start, null)).Field);
        Assert.Equal("end", Assert.Throws<DomainValidationException>(() =>
            new DoctorScheduleException(Tenant, Doctor, ScheduleExceptionKind.Vacation, start, start.AddDays(400), null)).Field);
    }
}
