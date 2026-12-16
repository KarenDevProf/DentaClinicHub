using System.Net;
using System.Net.Http.Json;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Scheduling;

/// <summary>Task 3.7: free start times and series on a real SQL Server (same setup as task 3.3).</summary>
public sealed partial class BookingApiTests
{
    private string Day(int plusDays = 0) => _day.AddDays(plusDays).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private async Task<FreeSlotsResponse> SlotsAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<FreeSlotsResponse>(Url($"/availability?branchId={_branch}&{query}"), Ct))!;

    [Fact]
    public async Task Free_times_skip_visits_absences_and_closed_days_and_can_be_booked()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        await CreatedAsync(PostAsync(reception, Request(At(9, 0))));

        // The doctor's cleaning takes 45 minutes: after the 09:00–10:00 filling, then 15-minute steps.
        var cleaning = await SlotsAsync(reception, $"serviceIds={_cleaning}&doctorId={_doctor}&from={Day()}&days=3&step=15&limit=50");
        Assert.Equal((At(10, 0), At(10, 45), _chair1), (cleaning.Slots[0].StartAtUtc, cleaning.Slots[0].EndAtUtc, cleaning.Slots[0].ChairId));
        Assert.All(cleaning.Slots, s => Assert.Equal(_doctor, s.DoctorId));
        Assert.DoesNotContain(cleaning.Slots, s => s.StartAtUtc >= At(0, 0, 1) && s.StartAtUtc < At(0, 0, 2)); // closed day
        Assert.DoesNotContain(cleaning.Slots, s => s.StartAtUtc < At(12, 0, 2) && s.EndAtUtc > At(10, 0, 2)); // vacation
        Assert.Contains(cleaning.Slots, s => s.StartAtUtc == At(9, 15, 2)); // ends right when the vacation starts

        // Any doctor for a filling: the other doctor is free at 09:00, in the other chair.
        var anyDoctor = await SlotsAsync(reception, $"serviceIds={_filling}&from={Day()}&days=1&limit=2");
        Assert.Equal((At(9, 0), _secondDoctor, _chair2), (anyDoctor.Slots[0].StartAtUtc, anyDoctor.Slots[0].DoctorId, anyDoctor.Slots[0].ChairId));
        Assert.Equal("Chair 2", anyDoctor.Slots[0].ChairName);

        // The suggestion is bookable as is.
        var first = cleaning.Slots[0];
        await CreatedAsync(PostAsync(reception, Request(first.StartAtUtc, first.DoctorId, first.ChairId, [_cleaning])));
        var after = await SlotsAsync(reception, $"serviceIds={_cleaning}&doctorId={_doctor}&from={Day()}&days=1&step=15&limit=1");
        Assert.Equal(At(10, 45), Assert.Single(after.Slots).StartAtUtc);
    }

    [Fact]
    public async Task Free_time_search_checks_its_input_and_the_clinic()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);

        await AssertInvalidAsync(reception.GetAsync(Url($"/availability?branchId={_branch}"), Ct), "durationMinutes", "required");
        await AssertInvalidAsync(reception.GetAsync(Url($"/availability?branchId={_branch}&durationMinutes=30&step=20"), Ct), "step", "invalid");
        await AssertInvalidAsync(reception.GetAsync(Url($"/availability?branchId={_branch}&durationMinutes=30&days=40"), Ct), "days", "invalid");
        await AssertInvalidAsync(
            reception.GetAsync(Url($"/availability?branchId={_branch}&serviceIds={_cleaning}&doctorId={_secondDoctor}"), Ct), "serviceIds", "notProvided");
        Assert.Equal(HttpStatusCode.NotFound,
            (await ownerB.GetAsync(new Uri($"/api/v1/tenants/{_data.TenantB}/availability?branchId={_branch}&durationMinutes=30", UriKind.Relative), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_series_books_each_date_on_its_own_reports_the_rest_and_is_safe_to_repeat()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        await CreatedAsync(PostAsync(reception, Request(At(11, 30, 7), _doctor, _chair2)));
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            if (!await db.ClosureDays.AnyAsync(c => c.Date == _day.AddDays(14), Ct))
            {
                db.ClosureDays.Add(new ClosureDay(_data.TenantA, _branch, _day.AddDays(14), "Holiday"));
                await db.SaveChangesAsync(Ct);
            }
        }

        var request = new CreateAppointmentSeriesRequest(_branch, _patient, _doctor, _chair1, At(11, 0), [_filling], null, "Phone", "Control", null, 1, 3);
        async Task<AppointmentSeriesResponse> SendAsync()
        {
            var message = new HttpRequestMessage(HttpMethod.Post, Url("/appointments/series")) { Content = JsonContent.Create(request) };
            message.Headers.Add("Idempotency-Key", "series-1");
            var response = await reception.SendAsync(message, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<AppointmentSeriesResponse>(Ct))!;
        }

        var result = await SendAsync();

        Assert.Equal([At(11, 0)], result.Created.Select(a => a.StartAtUtc));
        Assert.Equal([new SeriesSkippedDto(At(11, 0, 7), "doctorBusy"), new SeriesSkippedDto(At(11, 0, 14), "closedDay")], result.Skipped);

        var again = await SendAsync();
        Assert.Equal(result.Created.Select(a => a.Id), again.Created.Select(a => a.Id));
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            Assert.Equal(1, await db.Appointments.CountAsync(a => a.StartAtUtc == At(11, 0), Ct));
        }

        var single = await reception.PostAsJsonAsync(Url("/appointments/series"), request with { Count = 1 }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, single.StatusCode);
    }
}
