using System.Net;
using System.Net.Http.Json;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Scheduling;

/// <summary>Task 3.4: the state machine, cancellation, no-show and atomic rescheduling (same setup as task 3.3).</summary>
public sealed partial class BookingApiTests
{
    private Task<HttpResponseMessage> StepAsync(HttpClient client, Guid id, string action, object? body = null) =>
        body is null
            ? client.PostAsync(Url($"/appointments/{id}/{action}"), null, Ct)
            : client.PostAsJsonAsync(Url($"/appointments/{id}/{action}"), body, Ct);

    private static async Task<AppointmentResponse> OkAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AppointmentResponse>(Ct))!;
    }

    [Fact]
    public async Task A_visit_goes_from_scheduled_to_completed_and_each_step_is_in_the_history()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var visit = await CreatedAsync(PostAsync(reception, Request(At(10, 0))));
        Assert.Equal(["confirm", "arrive", "cancel", "reschedule"], visit.AllowedActions); // no-show only after the start

        Assert.Equal("Confirmed", (await OkAsync(StepAsync(reception, visit.Id, "confirm"))).Status);
        await AssertInvalidAsync(StepAsync(reception, visit.Id, "confirm"), "status", "invalidTransition");
        Assert.Equal("Arrived", (await OkAsync(StepAsync(reception, visit.Id, "arrive"))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await StepAsync(reception, visit.Id, "start")).StatusCode); // clinical step
        var inProgress = await OkAsync(StepAsync(doctor, visit.Id, "start"));
        Assert.Equal("InProgress", inProgress.Status);
        Assert.Equal(inProgress.Id, (await OkAsync(StepAsync(doctor, visit.Id, "start"))).Id); // a second start is harmless
        await AssertInvalidAsync(StepAsync(reception, visit.Id, "cancel", new CancelAppointmentRequest("Left")), "status", "invalidTransition");

        // Task 4.2: a visit is completed only with a final clinical note.
        await AssertInvalidAsync(StepAsync(doctor, visit.Id, "complete"), "note", "notFinalized");
        var encounter = inProgress.EncounterId!.Value;
        (await doctor.PutAsJsonAsync(Url($"/encounters/{encounter}/note/draft"),
            new SaveClinicalNoteDraftRequest(0, new ClinicalNoteSections("Pain", null, "Caries 36", null)), Ct)).EnsureSuccessStatusCode();
        (await doctor.PostAsJsonAsync(Url($"/encounters/{encounter}/note/finalize"), new FinalizeClinicalNoteRequest(1), Ct)).EnsureSuccessStatusCode();
        var completed = await OkAsync(StepAsync(doctor, visit.Id, "complete"));
        Assert.Equal("Completed", completed.Status);
        Assert.Empty(completed.AllowedActions);
        await AssertInvalidAsync(StepAsync(reception, visit.Id, "reschedule", new RescheduleAppointmentRequest(At(12, 0), null, null, null)), "status", "invalidTransition");

        var history = (await reception.GetFromJsonAsync<AppointmentStatusChangeDto[]>(Url($"/appointments/{visit.Id}/history"), Ct))!;
        Assert.Equal(["Scheduled", "Confirmed", "Arrived", "InProgress", "Completed"], history.Select(h => h.ToStatus));
        Assert.Equal([null, "Scheduled", "Confirmed", "Arrived", "InProgress"], history.Select(h => h.FromStatus));
        Assert.Equal(["Receptionist A", "Receptionist A", "Receptionist A", "Doctor AB", "Doctor AB"], history.Select(h => h.ChangedBy));
    }

    [Fact]
    public async Task A_cancelled_visit_needs_a_reason_and_frees_the_time()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var visit = await CreatedAsync(PostAsync(reception, Request(At(10, 0))));

        Assert.Equal(HttpStatusCode.Forbidden, (await StepAsync(doctor, visit.Id, "cancel", new CancelAppointmentRequest("Ill"))).StatusCode);
        await AssertInvalidAsync(StepAsync(reception, visit.Id, "cancel", new CancelAppointmentRequest(" ")), "reason", "required");
        var cancelled = await OkAsync(StepAsync(reception, visit.Id, "cancel", new CancelAppointmentRequest("Patient is ill")));
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal("Patient is ill", cancelled.CancelReason);

        await CreatedAsync(PostAsync(reception, Request(At(10, 0))));
        var history = (await reception.GetFromJsonAsync<AppointmentStatusChangeDto[]>(Url($"/appointments/{visit.Id}/history"), Ct))!;
        Assert.Equal("Patient is ill", history[^1].Reason);
    }

    [Fact]
    public async Task A_no_show_is_marked_only_after_the_start_and_frees_the_rest_of_the_time()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var future = await CreatedAsync(PostAsync(reception, Request(At(10, 0))));
        await AssertInvalidAsync(StepAsync(reception, future.Id, "no-show"), "status", "tooEarly");

        // A visit that started a few minutes ago (written directly: the API does not book the past).
        Guid started;
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            var nowTicks = DateTimeOffset.UtcNow.UtcTicks;
            var start = new DateTimeOffset(nowTicks - (nowTicks % TimeSpan.FromMinutes(5).Ticks), TimeSpan.Zero).AddMinutes(-10);
            var visit = new Appointment(_data.TenantA, new AppointmentSlot(_branch, _secondDoctor, _chair2, start, start.AddMinutes(60)),
                _patient, BookingSource.Reception, null, null, null, start.AddDays(-1));
            db.Appointments.Add(visit);
            await db.SaveChangesAsync(Ct);
            started = visit.Id;
        }

        Assert.Equal("NoShow", (await OkAsync(StepAsync(reception, started, "no-show"))).Status);
        await AssertInvalidAsync(StepAsync(reception, started, "arrive"), "status", "invalidTransition");
    }

    [Fact]
    public async Task Rescheduling_checks_the_new_slot_and_keeps_the_visit_in_place_on_error()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var visit = await CreatedAsync(PostAsync(reception, Request(At(10, 0))));
        await CreatedAsync(PostAsync(reception, Request(At(14, 0))));
        await OkAsync(StepAsync(reception, visit.Id, "confirm"));

        await AssertSlotUnavailableAsync(StepAsync(reception, visit.Id, "reschedule", new RescheduleAppointmentRequest(At(13, 30), null, null, null)), "doctorBusy");
        await AssertSlotUnavailableAsync(StepAsync(reception, visit.Id, "reschedule", new RescheduleAppointmentRequest(At(17, 30), null, null, null)), "outsideShift");
        var unchanged = (await reception.GetFromJsonAsync<AppointmentResponse>(Url($"/appointments/{visit.Id}"), Ct))!;
        Assert.Equal(At(10, 0), unchanged.StartAtUtc);

        // Overlapping its own old time is fine; the length and the status stay.
        var moved = await OkAsync(StepAsync(reception, visit.Id, "reschedule", new RescheduleAppointmentRequest(At(10, 30), null, _chair2, null)));
        Assert.Equal((At(10, 30), At(11, 30), "Confirmed", "Chair 2"), (moved.StartAtUtc, moved.EndAtUtc, moved.Status, moved.ChairName));

        // The old chair time is free again; another doctor who does not provide the service cannot take the visit.
        await CreatedAsync(PostAsync(reception, Request(At(10, 0), doctor: _secondDoctor, chair: _chair1)));
        var cleaning = await CreatedAsync(PostAsync(reception, Request(At(16, 0), services: [_cleaning])));
        await AssertInvalidAsync(StepAsync(reception, cleaning.Id, "reschedule", new RescheduleAppointmentRequest(At(16, 0), _secondDoctor, null, null)), "serviceIds", "notProvided");
        var otherDoctor = await OkAsync(StepAsync(reception, moved.Id, "reschedule", new RescheduleAppointmentRequest(At(12, 0), _secondDoctor, null, null)));
        Assert.Equal("Admin A", otherDoctor.DoctorName);
        Assert.Equal(HttpStatusCode.NotFound,
            (await StepAsync(reception, Guid.CreateVersion7(), "reschedule", new RescheduleAppointmentRequest(At(12, 0), null, null, null))).StatusCode);
    }

    [Fact]
    public async Task Two_visits_moved_to_the_same_time_at_once_leave_exactly_one_there()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var first = await CreatedAsync(PostAsync(reception, Request(At(10, 0))));
        var second = await CreatedAsync(PostAsync(reception, Request(At(12, 0), chair: _chair2)));

        var responses = await Task.WhenAll(
            StepAsync(reception, first.Id, "reschedule", new RescheduleAppointmentRequest(At(15, 0), null, null, null)),
            StepAsync(reception, second.Id, "reschedule", new RescheduleAppointmentRequest(At(15, 0), null, null, null)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        Assert.Equal(1, await db.Appointments.CountAsync(a => a.DoctorId == _doctor && a.StartAtUtc == At(15, 0), Ct));
    }
}
