using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Patients;

/// <summary>Task 3.2: representatives, consents, notes and the activity of a patient card.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class PatientRelationsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task AssertCodeAsync(Task<HttpResponseMessage> request, string code)
    {
        var response = await request;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    private async Task<PatientListItem> FindAsync(HttpClient client, string name) =>
        (await client.GetFromJsonAsync<PatientSearchResponse>(Url($"/patients?search={Uri.EscapeDataString(name)}"), Ct))!
        .Items.Single(p => p.FullName == name);

    private static SavePatientRequest Person(string first, DateOnly? dob) =>
        new(first, "Demoyan", null, dob, null, "+374 99 000000", null, null, null, null, null);

    [Fact]
    public async Task A_minor_gets_representatives_and_a_consent_signed_by_one_with_confirmed_authority()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var mother = await ReadAsync<PatientResponse>(reception.PostAsJsonAsync(Url("/patients"), Person("Anahit", new DateOnly(1988, 1, 1)), Ct));
        var child = await ReadAsync<PatientResponse>(reception.PostAsJsonAsync(Url("/patients"), Person("Davit", new DateOnly(2016, 6, 1)), Ct));
        Assert.True(child.IsMinor);
        Assert.False(child.HasActiveDataConsent);
        var guardians = Url($"/patients/{child.Id}/guardians");

        await AssertCodeAsync(reception.PostAsJsonAsync(Url($"/patients/{mother.Id}/guardians"),
            new SaveGuardianRequest(null, "Someone", null, "Mother"), Ct), "notMinor");
        await AssertCodeAsync(reception.PostAsJsonAsync(guardians, new SaveGuardianRequest(child.Id, null, null, "Mother"), Ct), "self");
        await AssertCodeAsync(reception.PostAsJsonAsync(guardians, new SaveGuardianRequest(null, "Someone", null, "Aunt"), Ct), "invalid");
        var otherChild = await FindAsync(reception, "Petrosyan Child");
        await AssertCodeAsync(reception.PostAsJsonAsync(guardians, new SaveGuardianRequest(otherChild.Id, null, null, "Other"), Ct), "guardianMinor");

        var byCard = await ReadAsync<GuardianResponse>(reception.PostAsJsonAsync(guardians, new SaveGuardianRequest(mother.Id, null, null, "Mother"), Ct));
        Assert.Equal("Demoyan Anahit", byCard.DisplayName);
        Assert.Equal(mother.PatientNumber, byCard.GuardianPatientNumber);
        Assert.Equal("+37499000000", byCard.Phone); // taken from the card
        await AssertCodeAsync(reception.PostAsJsonAsync(guardians, new SaveGuardianRequest(mother.Id, null, null, "Mother"), Ct), "duplicate");
        var byName = await ReadAsync<GuardianResponse>(reception.PostAsJsonAsync(guardians,
            new SaveGuardianRequest(null, "Demoyan Samvel", "077 555555", "Grandparent"), Ct));

        // Consent for a minor: a representative must sign, with authority confirmed first.
        var consents = Url($"/patients/{child.Id}/consents");
        await AssertCodeAsync(reception.PostAsJsonAsync(consents, new RecordConsentRequest("PersonalData", "Paper", null), Ct), "guardianRequired");
        await AssertCodeAsync(reception.PostAsJsonAsync(consents, new RecordConsentRequest("PersonalData", "Paper", byCard.Id), Ct), "authorityNotConfirmed");
        await AssertCodeAsync(reception.PostAsJsonAsync(Url($"/patients/{child.Id}/guardians/{byCard.Id}/confirm-authority"),
            new ConfirmGuardianAuthorityRequest(" "), Ct), "required");
        var confirmed = await ReadAsync<GuardianResponse>(reception.PostAsJsonAsync(
            Url($"/patients/{child.Id}/guardians/{byCard.Id}/confirm-authority"), new ConfirmGuardianAuthorityRequest("Birth certificate"), Ct));
        Assert.True(confirmed.IsAuthorityConfirmed);

        var consent = await ReadAsync<ConsentResponse>(reception.PostAsJsonAsync(consents, new RecordConsentRequest("PersonalData", "Paper", byCard.Id), Ct));
        Assert.Equal("Demoyan Anahit", consent.SignedBy);
        Assert.Equal("Receptionist A", consent.RecordedBy);
        Assert.True(consent.IsActive);
        Assert.True(consent.IsCurrentVersion);
        Assert.True((await reception.GetFromJsonAsync<PatientResponse>(Url($"/patients/{child.Id}"), Ct))!.HasActiveDataConsent);

        // The representative who signed stays; one who did not can be removed.
        await AssertCodeAsync(reception.DeleteAsync(Url($"/patients/{child.Id}/guardians/{byCard.Id}"), Ct), "inUse");
        Assert.Equal(HttpStatusCode.NoContent, (await reception.DeleteAsync(Url($"/patients/{child.Id}/guardians/{byName.Id}"), Ct)).StatusCode);
        Assert.Equal([byCard.Id], (await reception.GetFromJsonAsync<GuardianResponse[]>(guardians, Ct))!.Select(g => g.Id));
    }

    [Fact]
    public async Task A_new_consent_supersedes_the_previous_one_and_a_revoked_consent_keeps_its_record()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var adult = await FindAsync(reception, "Petrosyan Anna");
        var consents = Url($"/patients/{adult.Id}/consents");

        await AssertCodeAsync(reception.PostAsJsonAsync(consents, new RecordConsentRequest("PersonalData", "Paper", Guid.CreateVersion7()), Ct), "invalid");
        await AssertCodeAsync(reception.PostAsJsonAsync(consents, new RecordConsentRequest("Marketing", "Paper", null), Ct), "invalid");
        var first = await ReadAsync<ConsentResponse>(reception.PostAsJsonAsync(consents, new RecordConsentRequest("PersonalData", "Paper", null), Ct));
        Assert.Null(first.SignedBy);
        var second = await ReadAsync<ConsentResponse>(reception.PostAsJsonAsync(consents, new RecordConsentRequest("PersonalData", "Paper", null), Ct));

        var all = (await reception.GetFromJsonAsync<ConsentResponse[]>(consents, Ct))!;
        Assert.Equal(second.Id, Assert.Single(all, c => c.IsActive).Id);
        Assert.NotNull(all.Single(c => c.Id == first.Id).RevokedAtUtc);

        var revoked = await ReadAsync<ConsentResponse>(reception.PostAsync(Url($"/patients/{adult.Id}/consents/{second.Id}/revoke"), null, Ct));
        Assert.False(revoked.IsActive);
        Assert.Equal("Receptionist A", revoked.RevokedBy);
        await AssertCodeAsync(reception.PostAsync(Url($"/patients/{adult.Id}/consents/{second.Id}/revoke"), null, Ct), "archived");
        Assert.Equal(2, (await reception.GetFromJsonAsync<ConsentResponse[]>(consents, Ct))!.Length);
        Assert.False((await reception.GetFromJsonAsync<PatientResponse>(Url($"/patients/{adult.Id}"), Ct))!.HasActiveDataConsent);
    }

    [Fact]
    public async Task Consent_templates_are_drafts_until_a_lawyer_approves_them()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var template = Assert.Single((await reception.GetFromJsonAsync<ConsentTemplateResponse[]>(Url("/consent-templates"), Ct))!);

        Assert.Equal("PersonalData", template.Kind);
        Assert.True(template.IsDraft);
        Assert.Contains("hy", template.Text.Keys);
    }

    [Fact]
    public async Task Only_the_author_edits_a_note_and_the_author_or_a_manager_removes_it()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var patient = await FindAsync(reception, "Petrosyan Anna");
        var notes = Url($"/patients/{patient.Id}/notes");

        await AssertCodeAsync(doctor.PostAsJsonAsync(notes, new SaveNoteRequest(" "), Ct), "required");
        var note = await ReadAsync<NoteResponse>(doctor.PostAsJsonAsync(notes, new SaveNoteRequest("Afraid of injections"), Ct));
        Assert.Equal("Doctor AB", note.Author);
        Assert.True(note.CanEdit);

        var seen = (await reception.GetFromJsonAsync<NoteResponse[]>(notes, Ct))!;
        Assert.Equal(["Afraid of injections", "Prefers mornings"], seen.Select(n => n.Text));
        Assert.False(seen[0].CanEdit);
        Assert.False(seen[0].CanRemove);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PutAsJsonAsync(Url($"/patients/{patient.Id}/notes/{note.Id}"), new SaveNoteRequest("x"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.DeleteAsync(Url($"/patients/{patient.Id}/notes/{note.Id}"), Ct)).StatusCode);

        var edited = await ReadAsync<NoteResponse>(doctor.PutAsJsonAsync(Url($"/patients/{patient.Id}/notes/{note.Id}"), new SaveNoteRequest("Afraid of needles"), Ct));
        Assert.Equal("Afraid of needles", edited.Text);
        Assert.True(edited.UpdatedAtUtc >= edited.CreatedAtUtc);

        Assert.True((await owner.GetFromJsonAsync<NoteResponse[]>(notes, Ct))![0].CanRemove);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(Url($"/patients/{patient.Id}/notes/{note.Id}"), Ct)).StatusCode);
        Assert.Equal(["Prefers mornings"], (await reception.GetFromJsonAsync<NoteResponse[]>(notes, Ct))!.Select(n => n.Text));
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.PutAsJsonAsync(Url($"/patients/{patient.Id}/notes/{note.Id}"), new SaveNoteRequest("again"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Activity_shows_who_changed_the_card_and_its_records_without_values()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var patient = await ReadAsync<PatientResponse>(reception.PostAsJsonAsync(Url("/patients"), Person("Mariam", new DateOnly(1995, 2, 2)), Ct));
        await ReadAsync<PatientResponse>(reception.PutAsJsonAsync(Url($"/patients/{patient.Id}"),
            Person("Mariam", new DateOnly(1995, 2, 2)) with { Phone = "+374 99 111111" }, Ct));
        await ReadAsync<NoteResponse>(reception.PostAsJsonAsync(Url($"/patients/{patient.Id}/notes"), new SaveNoteRequest("Secret text"), Ct));
        await ReadAsync<ConsentResponse>(reception.PostAsJsonAsync(Url($"/patients/{patient.Id}/consents"), new RecordConsentRequest("PersonalData", "Paper", null), Ct));

        var activity = (await reception.GetFromJsonAsync<PatientActivityResponse[]>(Url($"/patients/{patient.Id}/activity"), Ct))!;

        Assert.Contains(activity, a => a is { Subject: "Patient", Action: "Created" });
        var update = Assert.Single(activity, a => a is { Subject: "Patient", Action: "Updated" });
        Assert.Equal(["Phone"], update.ChangedFields);
        Assert.Contains(activity, a => a is { Subject: "PatientNote", Action: "Created" });
        Assert.Contains(activity, a => a is { Subject: "PatientConsent", Action: "Created" });
        Assert.All(activity, a => Assert.Equal("Receptionist A", a.User));
        Assert.DoesNotContain("Secret text", JsonSerializer.Serialize(activity), StringComparison.Ordinal);
        Assert.DoesNotContain(activity, a => a.ChangedFields.Contains("RowVersion"));
    }

    [Fact]
    public async Task Records_of_another_clinic_are_not_found_and_a_card_of_another_clinic_cannot_be_a_representative()
    {
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var childA = await FindAsync(ownerA, "Petrosyan Child");
        var guardianA = (await ownerA.GetFromJsonAsync<GuardianResponse[]>(Url($"/patients/{childA.Id}/guardians"), Ct))![0];
        var bellaB = (await ownerB.GetFromJsonAsync<PatientSearchResponse>(
            new Uri($"/api/v1/tenants/{_data.TenantB}/patients?search=Bella", UriKind.Relative), Ct))!.Items.Single();

        // Clinic B's owner uses clinic B's URL with clinic A's ids.
        Uri B(string path) => new($"/api/v1/tenants/{_data.TenantB}{path}", UriKind.Relative);
        foreach (var path in new[] { "guardians", "consents", "notes", "activity" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await ownerB.GetAsync(B($"/patients/{childA.Id}/{path}"), Ct)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await ownerB.PostAsJsonAsync(B($"/patients/{childA.Id}/guardians/{guardianA.Id}/confirm-authority"),
            new ConfirmGuardianAuthorityRequest("Passport"), Ct)).StatusCode);

        // Clinic A cannot link clinic B's patient card as a representative.
        await AssertCodeAsync(ownerA.PostAsJsonAsync(Url($"/patients/{childA.Id}/guardians"),
            new SaveGuardianRequest(bellaB.Id, null, null, "Other"), Ct), "invalid");
    }
}
