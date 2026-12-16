using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Clinical;

/// <summary>Task 4.1: medical history versions, warnings, permissions, encryption and the read audit.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class MedicalHistoryApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private async Task<Guid> PatientAsync(HttpClient client)
    {
        var page = await client.GetFromJsonAsync<PatientSearchResponse>(Url("/patients?search=Petrosyan%20Anna"), Ct);
        return page!.Items.Single().Id;
    }

    private static SaveMedicalHistoryRequest History(int basedOn, string? allergies = null, bool none = false, string pregnancy = "Unknown") =>
        new(basedOn, allergies, none, "Hypertension", "Lisinopril 10 mg", "No adrenaline", pregnancy, "Anxious about injections");

    private static async Task<JsonElement> ProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        var response = await request;
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Doctor_adds_versions_and_sees_warnings_while_older_versions_stay()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var patient = await PatientAsync(doctor);
        var url = Url($"/patients/{patient}/medical-history");

        var empty = await doctor.GetFromJsonAsync<MedicalHistoryResponse>(url, Ct);
        Assert.Equal(0, empty!.Version);
        Assert.Equal("Unknown", empty.Pregnancy);
        Assert.False(empty.NoKnownAllergies);
        Assert.Empty(empty.Alerts);
        Assert.False((await doctor.GetFromJsonAsync<MedicalAlertsResponse>(Url($"/patients/{patient}/medical-alerts"), Ct))!.Recorded);

        var first = await (await doctor.PutAsJsonAsync(url, History(0, none: true), Ct)).Content.ReadFromJsonAsync<MedicalHistoryResponse>(Ct);
        Assert.Equal(1, first!.Version);
        Assert.Equal("Doctor AB", first.SavedBy);
        Assert.Equal([new MedicalAlertDto("contraindication", "No adrenaline")], first.Alerts);

        var second = await (await doctor.PutAsJsonAsync(url, History(1, allergies: "Lidocaine", pregnancy: "Yes"), Ct))
            .Content.ReadFromJsonAsync<MedicalHistoryResponse>(Ct);
        Assert.Equal(2, second!.Version);
        Assert.Equal(["allergy", "contraindication", "pregnancy"], second.Alerts.Select(a => a.Kind));

        // Someone saved meanwhile: a form opened on version 1 does not overwrite version 2.
        var stale = await ProblemAsync(doctor.PutAsJsonAsync(url, History(1), Ct), HttpStatusCode.Conflict);
        Assert.Equal("CONCURRENT_CHANGE", stale.GetProperty("code").GetString());

        var alerts = await doctor.GetFromJsonAsync<MedicalAlertsResponse>(Url($"/patients/{patient}/medical-alerts"), Ct);
        Assert.True(alerts!.Recorded);
        Assert.Contains(new MedicalAlertDto("allergy", "Lidocaine"), alerts.Alerts);

        var versions = (await doctor.GetFromJsonAsync<List<MedicalHistoryResponse>>(Url($"/patients/{patient}/medical-history/versions"), Ct))!;
        Assert.Equal([2, 1], versions.Select(v => v.Version));
        Assert.True(versions[1].NoKnownAllergies);
        Assert.Null(versions[1].Allergies);
    }

    [Fact]
    public async Task Contradictions_and_unknown_values_are_refused()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var url = Url($"/patients/{await PatientAsync(doctor)}/medical-history");

        var both = await ProblemAsync(doctor.PutAsJsonAsync(url, History(0, allergies: "Penicillin", none: true), Ct), HttpStatusCode.BadRequest);
        Assert.Equal("noKnownAllergies", both.GetProperty("field").GetString());
        var pregnancy = await ProblemAsync(doctor.PutAsJsonAsync(url, History(0, pregnancy: "Maybe"), Ct), HttpStatusCode.BadRequest);
        Assert.Equal("pregnancy", pregnancy.GetProperty("field").GetString());
        var tooLong = await ProblemAsync(doctor.PutAsJsonAsync(url, History(0, allergies: new string('a', 1001)), Ct), HttpStatusCode.BadRequest);
        Assert.Equal("allergies", tooLong.GetProperty("field").GetString());
    }

    [Fact]
    public async Task Receptionist_has_no_access_to_medical_data()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var patient = await PatientAsync(reception);

        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/patients/{patient}/medical-history"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/patients/{patient}/medical-alerts"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PutAsJsonAsync(Url($"/patients/{patient}/medical-history"), History(0), Ct)).StatusCode);
    }

    [Fact]
    public async Task Unknown_or_foreign_patient_is_404()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        Guid patientOfB;
        await using (var scope = _data.CreateScope(_data.TenantB, out var db))
        {
            patientOfB = await db.Patients.Select(p => p.Id).FirstAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Url($"/patients/{patientOfB}/medical-history"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.PutAsJsonAsync(Url($"/patients/{patientOfB}/medical-history"), History(0), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Url($"/patients/{Guid.NewGuid()}/medical-alerts"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Content_is_encrypted_and_reads_are_audited_without_content()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var patient = await PatientAsync(doctor);
        var url = Url($"/patients/{patient}/medical-history");
        (await doctor.PutAsJsonAsync(url, History(0, allergies: "Lidocaine"), Ct)).EnsureSuccessStatusCode();
        await doctor.GetFromJsonAsync<MedicalHistoryResponse>(url, Ct);
        await doctor.GetFromJsonAsync<MedicalAlertsResponse>(Url($"/patients/{patient}/medical-alerts"), Ct);

        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var stored = await db.MedicalHistoryRevisions.Where(r => r.PatientId == patient).Select(r => r.ProtectedContent).SingleAsync(Ct);
        Assert.DoesNotContain("Lidocaine", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("Hypertension", stored, StringComparison.Ordinal);

        var audit = await db.AuditLog.Where(a => a.EntityId == patient.ToString() || a.EntityType == "MedicalHistoryRevision")
            .OrderBy(a => a.OccurredAtUtc).ToListAsync(Ct);
        Assert.Contains(audit, a => a.EntityType == "MedicalHistoryRevision" && a.Action == "Created");
        Assert.Contains(audit, a => a.EntityType == "MedicalHistory" && a.Action == "Viewed" && a.UserId != null);
        Assert.Contains(audit, a => a.EntityType == "MedicalHistory" && a.Action == "AlertsViewed");
        Assert.All(audit, a => Assert.DoesNotContain("Lidocaine", a.ChangedProperties ?? string.Empty, StringComparison.Ordinal));
    }
}
