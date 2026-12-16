using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Clinical;

/// <summary>Task 4.2: start a visit, the note's draft → final → corrections, completion rule, permissions, encryption, audit.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class EncounterApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);
    private Guid _visit;
    private Guid _patient;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _data.InitializeAsync();

        // A patient who has arrived an hour ago (written directly: the API does not book the past).
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var seeded = await db.Appointments.AsNoTracking().FirstAsync(Ct);
        var service = await db.Services.Select(s => s.Id).FirstAsync(Ct);
        _patient = await db.Patients.Where(p => p.FirstName == "Anna").Select(p => p.Id).SingleAsync(Ct);
        var now = DateTimeOffset.UtcNow;
        var start = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(-1);
        var visit = new Appointment(_data.TenantA, new AppointmentSlot(seeded.BranchId, seeded.DoctorId, seeded.ChairId, start, start.AddMinutes(60)),
            _patient, BookingSource.Phone, null, null, null, start.AddDays(-1));
        visit.AddService(service, 60);
        db.Appointments.Add(visit);
        db.AppointmentStatusHistory.Add(visit.ChangeStatus(AppointmentStatus.Arrived, null, null, start));
        await db.SaveChangesAsync(Ct);
        _visit = visit.Id;
    }

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private static ClinicalNoteSections Sections(string complaints, string? examination = null) => new(complaints, null, examination, null);

    private async Task<Guid> StartAsync(HttpClient client)
    {
        var response = await client.PostAsync(Url($"/appointments/{_visit}/start"), null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var appointment = (await response.Content.ReadFromJsonAsync<AppointmentResponse>(Ct))!;
        Assert.Equal("InProgress", appointment.Status);
        return appointment.EncounterId!.Value;
    }

    private static async Task<EncounterResponse> OkAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EncounterResponse>(Ct))!;
    }

    private static async Task<JsonElement> ProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        var response = await request;
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Doctor_writes_finalizes_corrects_and_completes_the_visit()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var id = await StartAsync(doctor);
        Assert.Equal(id, await StartAsync(doctor)); // a second press opens the same visit

        var opened = await doctor.GetFromJsonAsync<EncounterResponse>(Url($"/encounters/{id}"), Ct);
        Assert.Equal("Open", opened!.Status);
        Assert.Equal("Draft", opened.Note.Status);
        Assert.Equal(0, opened.Note.DraftVersion);
        Assert.Equal(_visit, opened.AppointmentId);
        Assert.Equal("Doctor AB", opened.DoctorName);

        var draft = await OkAsync(doctor.PutAsJsonAsync(Url($"/encounters/{id}/note/draft"), new SaveClinicalNoteDraftRequest(0, Sections("Pain")), Ct));
        Assert.Equal(1, draft.Note.DraftVersion);
        draft = await OkAsync(doctor.PutAsJsonAsync(Url($"/encounters/{id}/note/draft"), new SaveClinicalNoteDraftRequest(1, Sections("Pain", "Caries 36")), Ct));
        Assert.Equal("Caries 36", draft.Note.Sections.Examination);
        Assert.Empty(draft.Note.Revisions);

        // A second tab opened on version 1 does not overwrite version 2.
        var stale = await ProblemAsync(doctor.PutAsJsonAsync(Url($"/encounters/{id}/note/draft"), new SaveClinicalNoteDraftRequest(1, Sections("Other")), Ct),
            HttpStatusCode.Conflict);
        Assert.Equal("CONCURRENT_CHANGE", stale.GetProperty("code").GetString());

        var final = await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/note/finalize"), new FinalizeClinicalNoteRequest(2), Ct));
        Assert.Equal("Finalized", final.Note.Status);
        Assert.Equal("Doctor AB", final.Note.FinalizedBy);
        Assert.Equal([1], final.Note.Revisions.Select(r => r.Number));

        // A final note is not edited: only corrected with a reason, and the first text stays.
        await ProblemAsync(doctor.PutAsJsonAsync(Url($"/encounters/{id}/note/draft"), new SaveClinicalNoteDraftRequest(2, Sections("x")), Ct), HttpStatusCode.BadRequest);
        var noReason = await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/note/amend"), new AmendClinicalNoteRequest(" ", Sections("Pain")), Ct),
            HttpStatusCode.BadRequest);
        Assert.Equal("reason", noReason.GetProperty("field").GetString());
        var amended = await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/note/amend"),
            new AmendClinicalNoteRequest("Wrong tooth", Sections("Pain", "Caries 37")), Ct));
        Assert.Equal("Amended", amended.Note.Status);
        Assert.Equal("Caries 37", amended.Note.Sections.Examination);
        Assert.Equal([2, 1], amended.Note.Revisions.Select(r => r.Number));
        Assert.Equal("Wrong tooth", amended.Note.Revisions[0].Reason);
        Assert.Equal("Caries 36", amended.Note.Revisions[1].Sections.Examination);

        var completed = await doctor.PostAsync(Url($"/appointments/{_visit}/complete"), null, Ct);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        Assert.Equal("Completed", (await doctor.GetFromJsonAsync<EncounterResponse>(Url($"/encounters/{id}"), Ct))!.Status);
        await ProblemAsync(doctor.PostAsync(Url($"/appointments/{_visit}/start"), null, Ct), HttpStatusCode.BadRequest);

        var list = (await doctor.GetFromJsonAsync<List<EncounterListItem>>(Url($"/patients/{_patient}/encounters"), Ct))!;
        var row = Assert.Single(list, e => e.Id == id);
        Assert.Equal(("Completed", "Amended"), (row.Status, row.NoteStatus));
    }

    [Fact]
    public async Task Completing_needs_a_started_visit_and_a_final_non_empty_note()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var notStarted = await ProblemAsync(doctor.PostAsync(Url($"/appointments/{_visit}/complete"), null, Ct), HttpStatusCode.BadRequest);
        Assert.Equal("notStarted", notStarted.GetProperty("code").GetString());

        var id = await StartAsync(doctor);
        var notFinal = await ProblemAsync(doctor.PostAsync(Url($"/appointments/{_visit}/complete"), null, Ct), HttpStatusCode.BadRequest);
        Assert.Equal("notFinalized", notFinal.GetProperty("code").GetString());

        var empty = await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/note/finalize"), new FinalizeClinicalNoteRequest(0), Ct), HttpStatusCode.BadRequest);
        Assert.Equal("note", empty.GetProperty("field").GetString());
        var tooLong = await ProblemAsync(doctor.PutAsJsonAsync(Url($"/encounters/{id}/note/draft"),
            new SaveClinicalNoteDraftRequest(0, Sections(new string('a', 4001))), Ct), HttpStatusCode.BadRequest);
        Assert.Equal("complaints", tooLong.GetProperty("field").GetString());
    }

    [Fact]
    public async Task Receptionist_neither_starts_nor_reads_visits()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PostAsync(Url($"/appointments/{_visit}/start"), null, Ct)).StatusCode);
        var id = await StartAsync(doctor);

        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/encounters/{id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/patients/{_patient}/encounters"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reception.PutAsJsonAsync(Url($"/encounters/{id}/note/draft"), new SaveClinicalNoteDraftRequest(0, Sections("x")), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reception.PostAsJsonAsync(Url($"/encounters/{id}/note/finalize"), new FinalizeClinicalNoteRequest(0), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PostAsync(Url($"/appointments/{_visit}/complete"), null, Ct)).StatusCode);

        // The calendar shows the receptionist that the visit has started, but not the note.
        var appointment = await reception.GetFromJsonAsync<AppointmentResponse>(Url($"/appointments/{_visit}"), Ct);
        Assert.Equal("InProgress", appointment!.Status);
    }

    [Fact]
    public async Task Visit_of_another_clinic_is_404()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        Guid encounterOfB;
        await using (var scope = _data.CreateScope(_data.TenantB, out var db))
        {
            encounterOfB = await db.Encounters.Select(e => e.Id).SingleAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Url($"/encounters/{encounterOfB}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await doctor.PostAsJsonAsync(Url($"/encounters/{encounterOfB}/note/amend"), new AmendClinicalNoteRequest("x", Sections("x")), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Url($"/encounters/{Guid.NewGuid()}"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Note_text_is_encrypted_and_opening_a_visit_is_audited_without_text()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var id = await StartAsync(doctor);
        await OkAsync(doctor.PutAsJsonAsync(Url($"/encounters/{id}/note/draft"), new SaveClinicalNoteDraftRequest(0, Sections("Toothache at night")), Ct));
        await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/note/finalize"), new FinalizeClinicalNoteRequest(1), Ct));
        await doctor.GetFromJsonAsync<EncounterResponse>(Url($"/encounters/{id}"), Ct);

        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var stored = await (from n in db.ClinicalNotes
                            join r in db.ClinicalNoteRevisions on n.Id equals r.NoteId
                            where n.EncounterId == id
                            select r.ProtectedContent).SingleAsync(Ct);
        Assert.DoesNotContain("Toothache", stored, StringComparison.Ordinal);

        var audit = await db.AuditLog.Where(a => a.EntityType == "Encounter" || a.EntityType.StartsWith("ClinicalNote")).ToListAsync(Ct);
        Assert.Contains(audit, a => a.EntityType == "Encounter" && a.Action == "Viewed" && a.EntityId == id.ToString() && a.UserId != null);
        Assert.Contains(audit, a => a.EntityType == "ClinicalNoteRevision" && a.Action == "Created");
        Assert.All(audit, a => Assert.DoesNotContain("Toothache", a.ChangedProperties ?? string.Empty, StringComparison.Ordinal));
    }
}
