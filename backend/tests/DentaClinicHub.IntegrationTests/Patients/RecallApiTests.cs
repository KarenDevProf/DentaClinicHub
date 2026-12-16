using System.Net;
using System.Net.Http.Json;
using DentaClinicHub.Application.Patients;
using DentaClinicHub.Application.Platform;
using DentaClinicHub.Application.Scheduling;
using DentaClinicHub.Contracts.Catalog;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Infrastructure.Persistence;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Patients;

/// <summary>Task 3.9: recall rule on a service, recalculation, the "time to invite" list and its marks.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class RecallApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private Guid _filling;
    private Guid _adult;
    private Guid _child;
    private Guid _branch;
    private Guid _chair;
    private Guid _doctor;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _data.InitializeAsync();
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        _filling = await db.Services.Select(s => s.Id).SingleAsync(Ct);
        _adult = await db.Patients.Where(p => p.FirstName == "Anna").Select(p => p.Id).SingleAsync(Ct);
        _child = await db.Patients.Where(p => p.FirstName == "Child").Select(p => p.Id).SingleAsync(Ct);
        var chair = await db.DentalChairs.FirstAsync(Ct);
        (_branch, _chair) = (chair.BranchId, chair.Id);
        _doctor = await db.Appointments.Select(a => a.DoctorId).FirstAsync(Ct);
    }

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path, Guid? tenant = null) => new($"/api/v1/tenants/{tenant ?? _data.TenantA}{path}", UriKind.Relative);

    [Fact]
    public async Task Service_keeps_a_recall_rule_of_1_to_60_months()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var service = (await owner.GetFromJsonAsync<List<ServiceResponse>>(Url("/services"), Ct))!.Single();
        Assert.Null(service.RecallIntervalMonths);

        var bad = await owner.PutAsJsonAsync(Url($"/services/{_filling}"), Save(service, 61), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var saved = await (await owner.PutAsJsonAsync(Url($"/services/{_filling}"), Save(service, 6), Ct)).Content.ReadFromJsonAsync<ServiceResponse>(Ct);
        Assert.Equal(6, saved!.RecallIntervalMonths);
    }

    [Fact]
    public async Task Due_patients_are_listed_until_they_have_a_future_visit_and_marks_move_them_between_lists()
    {
        await SetRuleAsync(6);
        var sevenMonthsAgo = DateTimeOffset.UtcNow.AddMonths(-7);
        await AddVisitAsync(_adult, sevenMonthsAgo, AppointmentStatus.Completed);
        await AddVisitAsync(_child, sevenMonthsAgo, AppointmentStatus.Completed);
        await AddVisitAsync(_child, DateTimeOffset.UtcNow.AddDays(10), AppointmentStatus.Scheduled); // already booked
        await RecalculateAsync();

        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var due = await ListAsync(reception, "due");
        var item = Assert.Single(due.Items);
        Assert.Equal(_adult, item.PatientId);
        Assert.Equal("Filling", item.ServiceName);
        Assert.Equal("Open", item.Status);
        Assert.Equal(item.LastVisitAtUtc.AddMonths(6), item.DueAtUtc);
        Assert.Equal("+37410111111", item.Phone); // stored normalized

        // Contacted: stays on the list with the note and who called.
        var contacted = await PostAsync<RecallItemResponse>(reception, $"/recalls/{item.Id}/contacted", new RecallMarkRequest("Will call back on Monday"));
        Assert.Equal("Contacted", contacted.Status);
        Assert.Equal("Receptionist A", contacted.LastContactBy);
        Assert.Single((await ListAsync(reception, "due")).Items);

        // Postponed: past dates are rejected; a future date moves the item to the postponed list.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var past = await reception.PostAsJsonAsync(Url($"/recalls/{item.Id}/postpone"), new PostponeRecallRequest(today.AddDays(-1), null), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);
        await PostAsync<RecallItemResponse>(reception, $"/recalls/{item.Id}/postpone", new PostponeRecallRequest(today.AddMonths(1), "After the holidays"));
        Assert.Empty((await ListAsync(reception, "due")).Items);
        Assert.Single((await ListAsync(reception, "postponed")).Items);

        // Declined, then back by mistake.
        await PostAsync<RecallItemResponse>(reception, $"/recalls/{item.Id}/decline", new RecallMarkRequest(null));
        Assert.Single((await ListAsync(reception, "declined")).Items);
        Assert.Empty((await ListAsync(reception, "postponed")).Items);
        var reopened = await PostAsync<RecallItemResponse>(reception, $"/recalls/{item.Id}/reopen", null);
        Assert.Equal("Open", reopened.Status);

        // A new visit removes the patient from the list at once, without waiting for the Worker.
        var booked = await AddVisitAsync(_adult, DateTimeOffset.UtcNow.AddDays(3), AppointmentStatus.Scheduled);
        Assert.Empty((await ListAsync(reception, "due")).Items);

        // A longer interval moves the due date ~5 months ahead: not on the list even with the widest horizon.
        await CancelAsync(booked);
        await SetRuleAsync(12);
        await RecalculateAsync();
        Assert.Empty((await ListAsync(reception, "due", RecallService.MaxDueWithinDays)).Items);

        // Removing the rule removes the items.
        await SetRuleAsync(null);
        await RecalculateAsync();
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        Assert.False(await db.PatientRecalls.AnyAsync(Ct));
    }

    [Fact]
    public async Task Completing_a_visit_writes_an_event_and_the_worker_handler_creates_the_item()
    {
        await SetRuleAsync(6);
        var visit = await AddVisitAsync(_adult, DateTimeOffset.UtcNow.AddHours(-2), AppointmentStatus.Arrived);

        // The real clinical path (task 4.2): start, a final note, then complete.
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var started = await (await owner.PostAsync(Url($"/appointments/{visit}/start"), null, Ct)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<AppointmentResponse>(Ct);
        var encounter = started!.EncounterId!.Value;
        (await owner.PutAsJsonAsync(Url($"/encounters/{encounter}/note/draft"),
            new SaveClinicalNoteDraftRequest(0, new ClinicalNoteSections("Check-up", null, null, null)), Ct)).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync(Url($"/encounters/{encounter}/note/finalize"), new FinalizeClinicalNoteRequest(1), Ct)).EnsureSuccessStatusCode();
        (await owner.PostAsync(Url($"/appointments/{visit}/complete"), null, Ct)).EnsureSuccessStatusCode();

        OutboxMessage message;
        await using (var scope = _data.CreateScope(null, out var db))
        {
            message = await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Type == AppointmentCompletedEvent.Type, Ct);
            Assert.Equal(_data.TenantA, message.TenantId);
            Assert.Contains(visit.ToString(), message.Payload, StringComparison.Ordinal);
            Assert.DoesNotContain("Anna", message.Payload, StringComparison.Ordinal);
        }

        // As the Worker runs it: own scope, the message's clinic.
        await using (var scope = _data.Factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<DentaClinicHub.Application.Common.ITenantContext>().UseTenant(_data.TenantA);
            var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().Single(h => h.MessageType == AppointmentCompletedEvent.Type);
            var envelope = new OutboxEnvelope(message.Id, message.TenantId, message.Type, message.Payload, message.OccurredAtUtc, 1);
            await handler.HandleAsync(envelope, Ct);
            await handler.HandleAsync(envelope, Ct); // at-least-once: a second run changes nothing

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var recall = await db.PatientRecalls.SingleAsync(r => r.PatientId == _adult && r.ServiceId == _filling, Ct);
            Assert.Equal(visit, recall.LastAppointmentId);
            Assert.Equal(recall.LastVisitAtUtc.AddMonths(6), recall.DueAtUtc);
        }
    }

    [Fact]
    public async Task Other_clinics_and_users_without_rights_cannot_see_or_mark_items()
    {
        Guid recallB;
        await using (var scope = _data.CreateScope(_data.TenantB, out var db))
        {
            recallB = await db.PatientRecalls.Select(r => r.Id).SingleAsync(Ct);
        }

        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.PostAsJsonAsync(Url($"/recalls/{recallB}/contacted"), new RecallMarkRequest(null), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.GetAsync(Url("/recalls", _data.TenantB), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ownerA.GetAsync(Url("/recalls?view=everything"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ownerA.GetAsync(Url("/recalls?dueWithinDays=365"), Ct)).StatusCode);
    }

    private static SaveServiceRequest Save(ServiceResponse s, int? months) =>
        new(s.CategoryId, s.Name, s.Description, s.DurationMinutes, s.ClassificationCode, s.HealthServiceCode, null, months);

    private async Task SetRuleAsync(int? months)
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        (await db.Services.SingleAsync(s => s.Id == _filling, Ct)).SetRecall(months);
        await db.SaveChangesAsync(Ct);
    }

    private async Task RecalculateAsync()
    {
        await using var scope = _data.CreateScope(_data.TenantA, out _);
        await scope.ServiceProvider.GetRequiredService<RecallService>().RecalculateAsync(null, Ct);
    }

    /// <summary>A visit straight in the database (the booking rules are tested elsewhere), moved to <paramref name="status"/>.</summary>
    private async Task<Guid> AddVisitAsync(Guid patientId, DateTimeOffset start, AppointmentStatus status)
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var start5 = new DateTimeOffset(start.Year, start.Month, start.Day, start.Hour, 0, 0, TimeSpan.Zero);
        var visit = new Appointment(_data.TenantA, new AppointmentSlot(_branch, _doctor, _chair, start5, start5.AddMinutes(60)),
            patientId, BookingSource.Phone, null, null, null, start5.AddDays(-1));
        visit.AddService(_filling, 60);
        db.Appointments.Add(visit);
        var path = status switch
        {
            AppointmentStatus.Completed => new[] { AppointmentStatus.Arrived, AppointmentStatus.InProgress, AppointmentStatus.Completed },
            AppointmentStatus.InProgress => [AppointmentStatus.Arrived, AppointmentStatus.InProgress],
            AppointmentStatus.Arrived => [AppointmentStatus.Arrived],
            _ => [],
        };
        foreach (var step in path)
        {
            db.AppointmentStatusHistory.Add(visit.ChangeStatus(step, null, null, start5));
        }

        await db.SaveChangesAsync(Ct);
        return visit.Id;
    }

    private async Task CancelAsync(Guid appointmentId)
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var visit = await db.Appointments.SingleAsync(a => a.Id == appointmentId, Ct);
        db.AppointmentStatusHistory.Add(visit.ChangeStatus(AppointmentStatus.Cancelled, "Test", null, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync(Ct);
    }

    private async Task<RecallListResponse> ListAsync(HttpClient client, string view, int days = 14) =>
        (await client.GetFromJsonAsync<RecallListResponse>(Url($"/recalls?view={view}&dueWithinDays={days}"), Ct))!;

    private async Task<T> PostAsync<T>(HttpClient client, string path, object? body)
    {
        var response = await client.PostAsJsonAsync(Url(path), body, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }
}
