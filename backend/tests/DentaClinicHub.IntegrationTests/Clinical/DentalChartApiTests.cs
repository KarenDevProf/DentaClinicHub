using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Clinical;

/// <summary>Task 4.3: tooth versions, the chart as of a date, surfaces by tooth, visits, permissions, encryption, audit.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class DentalChartApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);
    private Guid _anna;
    private Guid _child;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _data.InitializeAsync();
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        _anna = await db.Patients.Where(p => p.FirstName == "Anna").Select(p => p.Id).SingleAsync(Ct);
        _child = await db.Patients.Where(p => p.FirstName == "Child").Select(p => p.Id).SingleAsync(Ct);
    }

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private Uri Tooth(int tooth, Guid? patient = null) => Url($"/patients/{patient ?? _anna}/dental-chart/teeth/{tooth}");

    private static SaveToothRequest Save(int basedOn, params ToothConditionDto[] conditions) => new(basedOn, conditions, null, null, null);

    private static ToothConditionDto C(string code, params string[] surfaces) => new(code, surfaces);

    private static async Task<ToothRecordDto> OkAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ToothRecordDto>(Ct))!;
    }

    private static async Task<JsonElement> ProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        var response = await request;
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Each_save_is_a_new_version_and_the_chart_can_be_seen_as_of_a_date()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var empty = await doctor.GetFromJsonAsync<DentalChartResponse>(Url($"/patients/{_anna}/dental-chart"), Ct);
        Assert.Empty(empty!.Teeth); // no data, not "healthy"

        var caries = await OkAsync(doctor.PutAsJsonAsync(Tooth(36), Save(0, C("caries", "occlusal", "distal")), Ct));
        Assert.Equal(1, caries.Version);
        Assert.Equal([C("caries", "distal", "occlusal")], caries.Conditions, new ConditionComparer());
        Assert.Equal("Doctor AB", caries.RecordedBy);
        await OkAsync(doctor.PutAsJsonAsync(Tooth(11), Save(0, C("healthy")), Ct));
        await Task.Delay(20, Ct);
        var filled = await OkAsync(doctor.PutAsJsonAsync(Tooth(36), new SaveToothRequest(1, [C("filling", "distal", "occlusal")], "Composite", null, null), Ct));
        Assert.Equal(2, filled.Version);

        // A form opened on version 1 does not overwrite version 2.
        var stale = await ProblemAsync(doctor.PutAsJsonAsync(Tooth(36), Save(1, C("crown")), Ct), HttpStatusCode.Conflict);
        Assert.Equal("CONCURRENT_CHANGE", stale.GetProperty("code").GetString());

        var now = (await doctor.GetFromJsonAsync<DentalChartResponse>(Url($"/patients/{_anna}/dental-chart"), Ct))!;
        Assert.Equal([11, 36], now.Teeth.Select(t => t.Tooth));
        Assert.Equal("filling", now.Teeth[1].Conditions.Single().Code);
        Assert.Equal("Composite", now.Teeth[1].Note);

        var at = Uri.EscapeDataString(caries.RecordedAtUtc.ToString("O"));
        var before = (await doctor.GetFromJsonAsync<DentalChartResponse>(Url($"/patients/{_anna}/dental-chart?at={at}"), Ct))!;
        Assert.Equal("caries", before.Teeth.Single(t => t.Tooth == 36).Conditions.Single().Code);
        Assert.DoesNotContain(before.Teeth, t => t.Tooth == 11);

        var history = (await doctor.GetFromJsonAsync<List<ToothRecordDto>>(Url($"/patients/{_anna}/dental-chart/teeth/36/history"), Ct))!;
        Assert.Equal([2, 1], history.Select(h => h.Version));
    }

    [Fact]
    public async Task Surfaces_follow_the_tooth_and_contradictions_are_refused()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);

        Assert.Equal("surfaces", (await ProblemAsync(doctor.PutAsJsonAsync(Tooth(11), Save(0, C("caries", "occlusal")), Ct), HttpStatusCode.BadRequest))
            .GetProperty("field").GetString());
        Assert.Equal("contradictory", (await ProblemAsync(doctor.PutAsJsonAsync(Tooth(36), Save(0, C("healthy"), C("caries", "mesial")), Ct), HttpStatusCode.BadRequest))
            .GetProperty("code").GetString());
        Assert.Equal("tooth", (await ProblemAsync(doctor.PutAsJsonAsync(Tooth(19), Save(0, C("healthy")), Ct), HttpStatusCode.BadRequest))
            .GetProperty("field").GetString());
        Assert.Equal("conditions", (await ProblemAsync(doctor.PutAsJsonAsync(Tooth(36), Save(0, C("decay")), Ct), HttpStatusCode.BadRequest))
            .GetProperty("field").GetString());

        // Primary teeth of a child; "no data" again is a version too.
        var primary = await OkAsync(doctor.PutAsJsonAsync(Tooth(84, _child), Save(0, C("caries", "occlusal")), Ct));
        Assert.Equal(84, primary.Tooth);
        Assert.Empty((await OkAsync(doctor.PutAsJsonAsync(Tooth(84, _child), new SaveToothRequest(1, [], null, null, "Wrong tooth"), Ct))).Conditions);

        var catalog = (await doctor.GetFromJsonAsync<DentalChartCatalogResponse>(Url("/dental-chart/catalog"), Ct))!;
        Assert.Equal(52, catalog.Teeth.Count);
        Assert.Equal(["mesial", "distal", "incisal", "labial", "palatal"], catalog.Teeth.Single(t => t.Tooth == 11).Surfaces);
        Assert.Contains(catalog.Conditions, c => c is { Code: "filling", Kind: "Restoration", OnSurfaces: true });
    }

    [Fact]
    public async Task A_record_links_to_an_open_visit_of_the_same_patient_only()
    {
        Guid open, completed;
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            var seeded = await db.Encounters.SingleAsync(Ct); // the seeded visit of the first patient, still open
            var appointment = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == seeded.AppointmentId, Ct);
            Assert.Equal(_anna, appointment.PatientId);
            open = seeded.Id;
            var second = new Domain.Scheduling.Appointment(_data.TenantA,
                new Domain.Scheduling.AppointmentSlot(appointment.BranchId, appointment.DoctorId, appointment.ChairId, appointment.StartAtUtc.AddHours(2),
                    appointment.EndAtUtc.AddHours(2)), _anna, Domain.Scheduling.BookingSource.Phone, null, null, null, appointment.CreatedAtUtc);
            db.Appointments.Add(second);
            var done = new Encounter(_data.TenantA, second.Id, _anna, appointment.DoctorId, appointment.BranchId, appointment.StartAtUtc.AddHours(2));
            done.Complete(appointment.StartAtUtc.AddHours(3));
            db.Encounters.Add(done);
            await db.SaveChangesAsync(Ct);
            completed = done.Id;
        }

        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var linked = await OkAsync(doctor.PutAsJsonAsync(Tooth(46), new SaveToothRequest(0, [C("caries", "occlusal")], null, open, null), Ct));
        Assert.Equal(open, linked.EncounterId);

        Assert.Equal("encounterId", (await ProblemAsync(doctor.PutAsJsonAsync(Tooth(46), new SaveToothRequest(1, [C("healthy")], null, completed, null), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());
        Assert.Equal("encounterId", (await ProblemAsync(doctor.PutAsJsonAsync(Tooth(54, _child), new SaveToothRequest(0, [C("healthy")], null, open, null), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());
    }

    [Fact]
    public async Task Receptionist_has_no_access_and_another_clinic_is_404()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/patients/{_anna}/dental-chart"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/patients/{_anna}/dental-chart/teeth/36/history"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PutAsJsonAsync(Tooth(36), Save(0, C("healthy")), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url("/dental-chart/catalog"), Ct)).StatusCode);

        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        Guid patientOfB;
        await using (var scope = _data.CreateScope(_data.TenantB, out var db))
        {
            patientOfB = await db.Patients.Select(p => p.Id).FirstAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Url($"/patients/{patientOfB}/dental-chart"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.PutAsJsonAsync(Tooth(36, patientOfB), Save(0, C("healthy")), Ct)).StatusCode);
    }

    [Fact]
    public async Task Content_is_encrypted_and_reads_are_audited_without_content()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        await OkAsync(doctor.PutAsJsonAsync(Tooth(36), new SaveToothRequest(0, [C("caries", "occlusal")], "Deep lesion", null, null), Ct));
        await doctor.GetFromJsonAsync<DentalChartResponse>(Url($"/patients/{_anna}/dental-chart"), Ct);
        await doctor.GetFromJsonAsync<List<ToothRecordDto>>(Url($"/patients/{_anna}/dental-chart/teeth/36/history"), Ct);

        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var stored = await db.ToothRecords.Where(r => r.PatientId == _anna).Select(r => r.ProtectedContent).SingleAsync(Ct);
        Assert.DoesNotContain("caries", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("Deep lesion", stored, StringComparison.Ordinal);

        var audit = await db.AuditLog.Where(a => a.EntityType == "DentalChart" || a.EntityType == "ToothRecord").ToListAsync(Ct);
        Assert.Contains(audit, a => a.EntityType == "DentalChart" && a.Action == "Viewed" && a.EntityId == _anna.ToString() && a.UserId != null);
        Assert.Contains(audit, a => a.EntityType == "DentalChart" && a.Action == "ToothHistoryViewed");
        Assert.Contains(audit, a => a.EntityType == "ToothRecord" && a.Action == "Created");
        Assert.All(audit, a => Assert.DoesNotContain("Deep lesion", a.ChangedProperties ?? string.Empty, StringComparison.Ordinal));
    }

    private sealed class ConditionComparer : IEqualityComparer<ToothConditionDto>
    {
        public bool Equals(ToothConditionDto? x, ToothConditionDto? y) => x?.Code == y?.Code && (x?.Surfaces ?? []).SequenceEqual(y?.Surfaces ?? []);

        public int GetHashCode(ToothConditionDto obj) => obj.Code.GetHashCode(StringComparison.Ordinal);
    }
}
