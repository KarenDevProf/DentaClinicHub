using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Patients;

/// <summary>Task 3.1: patient cards, search in three scripts, card numbers, duplicates, ՀԾՀ.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class PatientApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private static SavePatientRequest Request(string first, string last, string? phone = null, DateOnly? dob = null) =>
        new(first, last, null, dob, null, phone, null, null, null, null, null);

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<PatientSearchResponse> SearchAsync(HttpClient client, string query, bool archived = false) =>
        (await client.GetFromJsonAsync<PatientSearchResponse>(Url($"/patients?search={Uri.EscapeDataString(query)}&includeArchived={archived}"), Ct))!;

    [Fact]
    public async Task Receptionist_creates_a_card_and_finds_it_in_any_script_by_phone_or_number()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var created = await ReadAsync<PatientResponse>(reception.PostAsJsonAsync(Url("/patients"),
            Request("Karen", "Hovhannisyan", "077 123456", new DateOnly(1985, 2, 3)), Ct));

        Assert.Equal(3, created.PatientNumber); // #1 and #2 are the seeded patients of clinic A
        Assert.Equal("+37477123456", created.Phone);
        Assert.Equal("hy-AM", created.PreferredLanguage);
        foreach (var query in new[] { "Հովհաննիսյան", "Ованнисян", "hovhan", "Կարեն", "123456", "+374 77", "3" })
        {
            var found = await SearchAsync(reception, query);
            Assert.Contains(found.Items, p => p.Id == created.Id);
            Assert.DoesNotContain(found.Items, p => p.FullName.Contains("Bella", StringComparison.Ordinal));
        }

        Assert.DoesNotContain((await SearchAsync(reception, "Petrosyan")).Items, p => p.Id == created.Id);
    }

    [Fact]
    public async Task Search_pages_and_sorts_by_last_name()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        foreach (var last in new[] { "Zakaryan", "Abrahamyan", "Mkrtchyan" })
        {
            await ReadAsync<PatientResponse>(owner.PostAsJsonAsync(Url("/patients"), Request("Test", last), Ct));
        }

        var page = (await owner.GetFromJsonAsync<PatientSearchResponse>(Url("/patients?page=1&pageSize=2"), Ct))!;
        var second = (await owner.GetFromJsonAsync<PatientSearchResponse>(Url("/patients?page=2&pageSize=2"), Ct))!;

        Assert.Equal(5, page.Total);
        Assert.Equal(["Abrahamyan Test", "Mkrtchyan Test"], page.Items.Select(p => p.FullName));
        Assert.Equal(["Petrosyan Anna", "Petrosyan Child"], second.Items.Select(p => p.FullName));
    }

    [Fact]
    public async Task Parallel_creates_get_distinct_card_numbers()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var created = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            ReadAsync<PatientResponse>(owner.PostAsJsonAsync(Url("/patients"), Request($"Name{i}", "Parallel"), Ct))));

        Assert.Equal(Enumerable.Range(3, 10), created.Select(p => p.PatientNumber).Order());
    }

    [Fact]
    public async Task Possible_duplicates_by_name_in_another_script_and_birth_date_or_by_phone()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var byName = (await reception.GetFromJsonAsync<PossibleDuplicatesResponse>(
            Url("/patients/duplicates?firstName=Աննա&lastName=Պետրոսյան&dateOfBirth=1990-05-01"), Ct))!;
        var byPhone = (await reception.GetFromJsonAsync<PossibleDuplicatesResponse>(
            Url("/patients/duplicates?phone=010111111"), Ct))!;
        var otherBirthday = (await reception.GetFromJsonAsync<PossibleDuplicatesResponse>(
            Url("/patients/duplicates?firstName=Anna&lastName=Petrosyan&dateOfBirth=1991-05-01"), Ct))!;

        Assert.Equal("Petrosyan Anna", Assert.Single(byName.Items).FullName);
        Assert.Equal(2, byPhone.Items.Count); // mother and child share the phone
        Assert.Empty(otherBirthday.Items);
    }

    [Fact]
    public async Task Public_services_number_is_encrypted_and_needs_its_own_permission()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var patient = await ReadAsync<PatientResponse>(reception.PostAsJsonAsync(Url("/patients"), Request("Lilit", "Sargsyan"), Ct));
        var path = Url($"/patients/{patient.Id}/public-services-number");

        var invalid = await reception.PutAsJsonAsync(path, new SetPublicServicesNumberRequest("12345"), Ct);
        await ReadAsync<PublicServicesNumberResponse>(reception.PutAsJsonAsync(path, new SetPublicServicesNumberRequest("1234 567890"), Ct));

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("1234567890", (await reception.GetFromJsonAsync<PublicServicesNumberResponse>(path, Ct))!.PublicServicesNumber);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.GetAsync(path, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.PutAsJsonAsync(path, new SetPublicServicesNumberRequest(null), Ct)).StatusCode);
        Assert.True((await doctor.GetFromJsonAsync<PatientResponse>(Url($"/patients/{patient.Id}"), Ct))!.HasPublicServicesNumber);

        await using (_data.CreateScope(_data.TenantA, out var db))
        {
            var stored = await db.Patients.Where(p => p.Id == patient.Id).Select(p => p.PublicServicesNumberEncrypted).SingleAsync(Ct);
            Assert.StartsWith("v1:", stored, StringComparison.Ordinal);
            Assert.DoesNotContain("1234567890", stored, StringComparison.Ordinal);
            var audit = await db.AuditLog.Where(a => a.EntityId == patient.Id.ToString()).Select(a => a.ChangedProperties).ToListAsync(Ct);
            Assert.DoesNotContain(audit, a => a != null && a.Contains("1234567890", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Archived_card_leaves_the_search_and_cannot_be_edited_until_restored()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var patient = await ReadAsync<PatientResponse>(owner.PostAsJsonAsync(Url("/patients"), Request("Gor", "Avetisyan"), Ct));

        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PostAsync(Url($"/patients/{patient.Id}/archive"), null, Ct)).StatusCode);
        await ReadAsync<PatientResponse>(owner.PostAsync(Url($"/patients/{patient.Id}/archive"), null, Ct));
        var edit = await owner.PutAsJsonAsync(Url($"/patients/{patient.Id}"), Request("Gor", "Avetisyan"), Ct);

        Assert.Empty((await SearchAsync(owner, "Avetisyan")).Items);
        Assert.True(Assert.Single((await SearchAsync(owner, "Avetisyan", archived: true)).Items).IsArchived);
        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);
        Assert.Equal("archived", (await edit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        await ReadAsync<PatientResponse>(owner.PostAsync(Url($"/patients/{patient.Id}/restore"), null, Ct));
        var updated = await ReadAsync<PatientResponse>(owner.PutAsJsonAsync(Url($"/patients/{patient.Id}"),
            Request("Gor", "Avetisyan", "+374 91 000000") with { Source = "Referral", Gender = "Male" }, Ct));
        Assert.Equal("Referral", updated.Source);
        Assert.Equal("Male", updated.Gender);
    }

    [Theory]
    [InlineData("", "Lastname", null, null, "firstName")]
    [InlineData("First", "Lastname", "12", null, "phone")]
    [InlineData("First", "Lastname", null, "Robot", "gender")]
    public async Task Invalid_cards_are_rejected_with_the_field(string first, string last, string? phone, string? gender, string field)
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var response = await owner.PostAsJsonAsync(Url("/patients"), Request(first, last, phone) with { Gender = gender }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(field, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("field").GetString());
    }

    [Fact]
    public async Task Card_of_another_clinic_is_not_found()
    {
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var patientB = (await ownerB.GetFromJsonAsync<PatientSearchResponse>(
            new Uri($"/api/v1/tenants/{_data.TenantB}/patients", UriKind.Relative), Ct))!.Items.First(p => p.FullName == "Petrosyan Bella");

        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.GetAsync(Url($"/patients/{patientB.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.PutAsJsonAsync(Url($"/patients/{patientB.Id}"), Request("X", "Y"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.GetAsync(Url($"/patients/{patientB.Id}/public-services-number"), Ct)).StatusCode);
    }
}
