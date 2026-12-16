using System.Net;
using System.Net.Http.Json;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Scheduling;

/// <summary>Task 3.5: the calendar grid data of a branch (same setup as task 3.3).</summary>
public sealed partial class BookingApiTests
{
    [Fact]
    public async Task The_calendar_turns_weekly_hours_into_utc_intervals_and_skips_closed_days()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var from = _day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var to = _day.AddDays(2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        var calendar = (await reception.GetFromJsonAsync<CalendarResponse>(Url($"/calendar?branchId={_branch}&from={from}&to={to}"), Ct))!;

        Assert.Equal("Asia/Yerevan", calendar.TimeZoneId);
        Assert.Equal(["Chair 1", "Chair 2"], calendar.Chairs.Select(c => c.Name));
        Assert.Equal(["Admin A", "Doctor AB"], calendar.Doctors.Select(d => d.Name));
        Assert.Equal([new TimeIntervalDto(At(8, 0), At(20, 0)), new TimeIntervalDto(At(8, 0, 2), At(20, 0, 2))], calendar.OpenHours);
        Assert.Equal(new DoctorIntervalDto(_doctor, At(9, 0), At(18, 0)), calendar.DoctorHours.Single(h => h.DoctorId == _doctor && h.StartAtUtc == At(9, 0)));
        Assert.Equal(4, calendar.DoctorHours.Count); // two doctors, two open days
        Assert.Equal(_day.AddDays(1), Assert.Single(calendar.ClosedDays).Date);
        var absence = Assert.Single(calendar.Absences);
        Assert.Equal((_doctor, At(10, 0, 2), At(12, 0, 2), "Vacation"), (absence.DoctorId, absence.StartAtUtc, absence.EndAtUtc, absence.Kind));
    }

    [Fact]
    public async Task The_calendar_range_is_at_most_a_week_and_belongs_to_the_clinic()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);

        await AssertInvalidAsync(reception.GetAsync(Url($"/calendar?branchId={_branch}&from=2027-03-01&to=2027-03-08"), Ct), "to", "invalid");
        Assert.Equal(HttpStatusCode.NotFound,
            (await ownerB.GetAsync(new Uri($"/api/v1/tenants/{_data.TenantB}/calendar?branchId={_branch}&from=2027-03-01&to=2027-03-01", UriKind.Relative), Ct)).StatusCode);
    }
}
