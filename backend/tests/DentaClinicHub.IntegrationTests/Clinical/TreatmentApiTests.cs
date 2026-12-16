using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Application.Clinical;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Clinical;

/// <summary>Task 4.4: diagnoses and done procedures at a visit, their effect on the chart, the billing event, permissions.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class TreatmentApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);
    private Guid _visit;
    private Guid _patient;
    private Guid _service;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _data.InitializeAsync();

        // A patient who has arrived an hour ago, and a service that leaves a filling on the tooth.
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var seeded = await db.Appointments.AsNoTracking().FirstAsync(Ct);
        var service = await db.Services.FirstAsync(Ct);
        service.SetChartCondition("filling");
        _service = service.Id;
        _patient = await db.Patients.Where(p => p.FirstName == "Anna").Select(p => p.Id).SingleAsync(Ct);
        var now = DateTimeOffset.UtcNow;
        var start = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(-1);
        var visit = new Appointment(_data.TenantA, new AppointmentSlot(seeded.BranchId, seeded.DoctorId, seeded.ChairId, start, start.AddMinutes(60)),
            _patient, BookingSource.Phone, null, null, null, start.AddDays(-1));
        visit.AddService(service.Id, 60);
        db.Appointments.Add(visit);
        db.AppointmentStatusHistory.Add(visit.ChangeStatus(AppointmentStatus.Arrived, null, null, start));
        await db.SaveChangesAsync(Ct);
        _visit = visit.Id;
    }

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private async Task<Guid> StartAsync(HttpClient client)
    {
        var response = await client.PostAsync(Url($"/appointments/{_visit}/start"), null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AppointmentResponse>(Ct))!.EncounterId!.Value;
    }

    private static async Task<EncounterTreatmentResponse> OkAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EncounterTreatmentResponse>(Ct))!;
    }

    private static async Task<JsonElement> ProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        var response = await request;
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Doctor_records_diagnoses_and_withdraws_a_wrong_one_with_a_reason()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var id = await StartAsync(doctor);
        Assert.Contains("K02.1", (await doctor.GetFromJsonAsync<List<string>>(Url("/diagnosis-codes"), Ct))!);

        await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses"), new AddDiagnosisRequest(36, "K02.1", null), Ct));
        var both = await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses"), new AddDiagnosisRequest(null, null, "Bruxism suspected"), Ct));
        Assert.Equal([("K02.1", (string?)null, (int?)36), (null, "Bruxism suspected", null)], both.Diagnoses.Select(d => (d.Code, d.Text, d.Tooth)));
        Assert.Equal("Doctor AB", both.Diagnoses[0].CreatedBy);

        Assert.Equal("code", (await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses"), new AddDiagnosisRequest(36, "J45", null), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());
        Assert.Equal("code", (await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses"), new AddDiagnosisRequest(36, null, " "), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());
        Assert.Equal("tooth", (await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses"), new AddDiagnosisRequest(19, "K02.1", null), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());

        var wrong = both.Diagnoses[1].Id;
        Assert.Equal("reason", (await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses/{wrong}/withdraw"), new WithdrawRequest(" "), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());
        var withdrawn = await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses/{wrong}/withdraw"), new WithdrawRequest("Not confirmed"), Ct));
        Assert.Equal("Not confirmed", withdrawn.Diagnoses[1].WithdrawnReason);
        Assert.NotNull(withdrawn.Diagnoses[1].WithdrawnAtUtc);
        Assert.Equal(2, withdrawn.Diagnoses.Count); // still visible
    }

    [Fact]
    public async Task A_done_filling_updates_the_chart_at_the_visit_and_is_handed_to_billing_once()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        (await doctor.PutAsJsonAsync(Url($"/patients/{_patient}/dental-chart/teeth/36"),
            new SaveToothRequest(0, [new ToothConditionDto("caries", ["occlusal", "distal"])], null, null, null), Ct)).EnsureSuccessStatusCode();
        var id = await StartAsync(doctor);

        var done = await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/procedures"), new AddProcedureRequest(_service, 36, ["occlusal"], "Composite"), Ct));
        var procedure = Assert.Single(done.Procedures);
        Assert.Equal((36, "filling", "Doctor AB"), (procedure.Tooth, procedure.ChartCondition, procedure.DoctorName));
        Assert.Equal(["occlusal"], procedure.Surfaces);

        var chart = (await doctor.GetFromJsonAsync<DentalChartResponse>(Url($"/patients/{_patient}/dental-chart"), Ct))!;
        var tooth = chart.Teeth.Single(t => t.Tooth == 36);
        Assert.Equal([("caries", "distal"), ("filling", "occlusal")], tooth.Conditions.Select(c => (c.Code, string.Join(',', c.Surfaces))));
        Assert.Equal(id, tooth.EncounterId);
        Assert.Equal("Composite", tooth.Note);

        var changes = (await doctor.GetFromJsonAsync<List<ToothChangeDto>>(Url($"/encounters/{id}/chart-changes"), Ct))!;
        var change = Assert.Single(changes);
        Assert.Equal(36, change.Tooth);
        Assert.Equal("caries", change.Before!.Conditions.Single().Code);
        Assert.Equal(2, change.After.Version);

        // A procedure without a tooth (e.g. a consultation) does not touch the chart.
        await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/procedures"), new AddProcedureRequest(_service, null, null, null), Ct));
        Assert.Single((await doctor.GetFromJsonAsync<List<ToothChangeDto>>(Url($"/encounters/{id}/chart-changes"), Ct))!);

        await using var scope = _data.CreateScope(null, out var db);
        var events = await db.OutboxMessages.AsNoTracking().Where(m => m.Type == ProcedurePerformedEvent.Type).ToListAsync(Ct);
        Assert.Equal(2, events.Count);
        Assert.Contains(events, e => e.Payload.Contains(procedure.Id.ToString(), StringComparison.Ordinal));
        Assert.All(events, e => Assert.DoesNotContain("Anna", e.Payload, StringComparison.Ordinal));
        Assert.All(events, e => Assert.Equal(_data.TenantA, e.TenantId));
    }

    [Fact]
    public async Task A_procedure_is_voided_only_with_a_reason_and_only_while_the_visit_is_open()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var id = await StartAsync(doctor);
        var procedure = (await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/procedures"), new AddProcedureRequest(_service, 46, ["mesial"], null), Ct)))
            .Procedures.Single().Id;
        Assert.Equal("surfaces", (await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/procedures"), new AddProcedureRequest(_service, 11, ["occlusal"], null), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());
        Assert.Equal("serviceId", (await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/procedures"), new AddProcedureRequest(Guid.NewGuid(), null, null, null), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());

        await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/procedures/{procedure}/void"), new WithdrawRequest(""), Ct), HttpStatusCode.BadRequest);
        var voided = await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/procedures/{procedure}/void"), new WithdrawRequest("Recorded twice"), Ct));
        Assert.Equal("Recorded twice", voided.Procedures.Single().VoidReason);

        // After the visit: nothing is added or voided (billing has it), diagnoses can still be withdrawn.
        (await doctor.PutAsJsonAsync(Url($"/encounters/{id}/note/draft"), new SaveClinicalNoteDraftRequest(0, new ClinicalNoteSections("Pain", null, null, null)), Ct))
            .EnsureSuccessStatusCode();
        (await doctor.PostAsJsonAsync(Url($"/encounters/{id}/note/finalize"), new FinalizeClinicalNoteRequest(1), Ct)).EnsureSuccessStatusCode();
        (await doctor.PostAsync(Url($"/appointments/{_visit}/complete"), null, Ct)).EnsureSuccessStatusCode();
        Assert.Equal("encounter", (await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/procedures"), new AddProcedureRequest(_service, null, null, null), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());
        await ProblemAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses"), new AddDiagnosisRequest(null, "K02.1", null), Ct), HttpStatusCode.BadRequest);

        await using var scope = _data.CreateScope(null, out var db);
        Assert.Equal(1, await db.OutboxMessages.CountAsync(m => m.Type == ProcedureVoidedEvent.Type, Ct));
    }

    [Fact]
    public async Task Receptionist_has_no_access_and_another_clinic_is_404()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var id = await StartAsync(doctor);

        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/encounters/{id}/treatment"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses"), new AddDiagnosisRequest(null, "K02.1", null), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PostAsJsonAsync(Url($"/encounters/{id}/procedures"), new AddProcedureRequest(_service, null, null, null), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/encounters/{id}/chart-changes"), Ct)).StatusCode);

        Guid encounterOfB;
        await using (var scope = _data.CreateScope(_data.TenantB, out var db))
        {
            encounterOfB = await db.Encounters.Select(e => e.Id).SingleAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Url($"/encounters/{encounterOfB}/treatment"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await doctor.PostAsJsonAsync(Url($"/encounters/{encounterOfB}/procedures"), new AddProcedureRequest(_service, null, null, null), Ct)).StatusCode);
    }

    [Fact]
    public async Task Diagnosis_text_is_encrypted_and_reads_are_audited()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var id = await StartAsync(doctor);
        await OkAsync(doctor.PostAsJsonAsync(Url($"/encounters/{id}/diagnoses"), new AddDiagnosisRequest(36, "K04.0", "Night pain"), Ct));
        await doctor.GetFromJsonAsync<EncounterTreatmentResponse>(Url($"/encounters/{id}/treatment"), Ct);

        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var stored = await db.Diagnoses.Where(d => d.EncounterId == id).Select(d => d.ProtectedContent).SingleAsync(Ct);
        Assert.DoesNotContain("K04.0", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("Night pain", stored, StringComparison.Ordinal);
        var audit = await db.AuditLog.Where(a => a.EntityType == "EncounterTreatment" || a.EntityType == "Diagnosis").ToListAsync(Ct);
        Assert.Contains(audit, a => a.EntityType == "EncounterTreatment" && a.Action == "Viewed" && a.EntityId == id.ToString());
        Assert.Contains(audit, a => a.EntityType == "Diagnosis" && a.Action == "Created");
        Assert.All(audit, a => Assert.DoesNotContain("Night pain", a.ChangedProperties ?? string.Empty, StringComparison.Ordinal));
    }
}
