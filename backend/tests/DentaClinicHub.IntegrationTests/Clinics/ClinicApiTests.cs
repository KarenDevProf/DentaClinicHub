using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Clinics;

/// <summary>Task 2.1: clinic details, branches with opening hours, non-working days, permissions and isolation.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class ClinicApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private static readonly OpeningIntervalDto[] WeekdaysWithLunch =
    [
        new(1, new TimeOnly(9, 0), new TimeOnly(13, 0)),
        new(1, new TimeOnly(14, 0), new TimeOnly(19, 0)),
        new(6, new TimeOnly(10, 0), new TimeOnly(15, 0)),
    ];

    [Fact]
    public async Task Owner_updates_clinic_details()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var request = new UpdateClinicRequest("Test Clinic A+", "Test Clinic A LLC", "01234567", "286.110.01234", "+374 10 000001",
            "info@a.test", "https://a.test", "1 Test Street", "Yerevan", "ru-RU");

        var response = await client.PutAsJsonAsync(Url(_data.TenantA, "/clinic"), request, Ct);
        response.EnsureSuccessStatusCode();
        var clinic = await client.GetFromJsonAsync<ClinicResponse>(Url(_data.TenantA, "/clinic"), Ct);

        Assert.NotNull(clinic);
        Assert.Equal(("Test Clinic A+", "01234567", "ru-RU", "AMD"), (clinic.Name, clinic.TaxNumber, clinic.DefaultLocale, clinic.Currency));
    }

    [Fact]
    public async Task Invalid_tax_number_returns_400_with_field_and_code()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var request = new UpdateClinicRequest("Test Clinic A", null, "12AB", null, null, null, null, null, null, "hy-AM");

        var response = await client.PutAsJsonAsync(Url(_data.TenantA, "/clinic"), request, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("taxNumber", problem.GetProperty("field").GetString());
        Assert.Equal("invalid", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Receptionist_can_read_but_not_change_clinic_settings()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var read = await client.GetAsync(Url(_data.TenantA, "/branches"), Ct);
        var change = await client.PostAsJsonAsync(Url(_data.TenantA, "/branches"), new SaveBranchRequest("Extra", null, null, null, null, null), Ct);
        var closure = await client.PostAsJsonAsync(Url(_data.TenantA, "/closure-days"), new CreateClosureDayRequest(null, new DateOnly(2027, 1, 1), "New Year"), Ct);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, change.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, closure.StatusCode);
    }

    [Fact]
    public async Task New_clinic_starts_with_one_branch_named_after_it()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);

        var branches = await client.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantB, "/branches"), Ct);

        var branch = Assert.Single(branches!);
        Assert.Equal(("Test Clinic B", "Asia/Yerevan", false), (branch.Name, branch.TimeZoneId, branch.IsArchived));
        Assert.Empty(branch.OpeningHours);
    }

    [Fact]
    public async Task Owner_creates_a_branch_with_opening_hours_and_edits_it()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var created = await (await client.PostAsJsonAsync(Url(_data.TenantA, "/branches"),
            new SaveBranchRequest("Arabkir", "2 Test Street", "Yerevan", "+374 10 000002", null, WeekdaysWithLunch), Ct))
            .Content.ReadFromJsonAsync<BranchResponse>(Ct);
        Assert.NotNull(created);
        Assert.Equal(WeekdaysWithLunch, created.OpeningHours);

        var updated = await client.PutAsJsonAsync(Url(_data.TenantA, $"/branches/{created.Id}"),
            new SaveBranchRequest("Arabkir 2", null, "Yerevan", null, "Asia/Yerevan", [new OpeningIntervalDto(7, new TimeOnly(10, 0), new TimeOnly(14, 0))]), Ct);
        updated.EnsureSuccessStatusCode();
        var branch = await client.GetFromJsonAsync<BranchResponse>(Url(_data.TenantA, $"/branches/{created.Id}"), Ct);

        Assert.Equal("Arabkir 2", branch!.Name);
        Assert.Equal([new OpeningIntervalDto(7, new TimeOnly(10, 0), new TimeOnly(14, 0))], branch.OpeningHours);
    }

    [Fact]
    public async Task Overlapping_hours_are_rejected()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        OpeningIntervalDto[] overlapping = [new(2, new TimeOnly(9, 0), new TimeOnly(14, 0)), new(2, new TimeOnly(13, 0), new TimeOnly(18, 0))];

        var response = await client.PostAsJsonAsync(Url(_data.TenantA, "/branches"), new SaveBranchRequest("Overlap", null, null, null, null, overlapping), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("overlap", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_last_active_branch_cannot_be_archived_but_another_can()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var main = Assert.Single((await client.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantA, "/branches"), Ct))!);

        var refused = await client.PostAsync(Url(_data.TenantA, $"/branches/{main.Id}/archive"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("lastActiveBranch", (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        var second = await (await client.PostAsJsonAsync(Url(_data.TenantA, "/branches"), new SaveBranchRequest("Second", null, null, null, null, null), Ct))
            .Content.ReadFromJsonAsync<BranchResponse>(Ct);
        var archived = await (await client.PostAsync(Url(_data.TenantA, $"/branches/{main.Id}/archive"), null, Ct)).Content.ReadFromJsonAsync<BranchResponse>(Ct);
        Assert.True(archived!.IsArchived);

        var restored = await (await client.PostAsync(Url(_data.TenantA, $"/branches/{main.Id}/restore"), null, Ct)).Content.ReadFromJsonAsync<BranchResponse>(Ct);
        Assert.False(restored!.IsArchived);
        Assert.NotNull(second);
    }

    [Fact]
    public async Task Branch_of_another_clinic_is_404_for_read_write_and_closures()
    {
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        var branchB = Assert.Single((await ownerB.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantB, "/branches"), Ct))!);
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var read = await ownerA.GetAsync(Url(_data.TenantA, $"/branches/{branchB.Id}"), Ct);
        var write = await ownerA.PutAsJsonAsync(Url(_data.TenantA, $"/branches/{branchB.Id}"), new SaveBranchRequest("Taken", null, null, null, null, null), Ct);
        var archive = await ownerA.PostAsync(Url(_data.TenantA, $"/branches/{branchB.Id}/archive"), null, Ct);
        var closure = await ownerA.PostAsJsonAsync(Url(_data.TenantA, "/closure-days"), new CreateClosureDayRequest(branchB.Id, new DateOnly(2027, 1, 2), "x"), Ct);

        Assert.All([read, write, archive, closure], r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        var stillB = await ownerB.GetFromJsonAsync<BranchResponse>(Url(_data.TenantB, $"/branches/{branchB.Id}"), Ct);
        Assert.Equal("Test Clinic B", stillB!.Name);
    }

    [Fact]
    public async Task Closure_days_are_added_listed_by_period_and_deleted()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var branch = Assert.Single((await client.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantA, "/branches"), Ct))!);

        var newYear = await (await client.PostAsJsonAsync(Url(_data.TenantA, "/closure-days"), new CreateClosureDayRequest(null, new DateOnly(2027, 1, 1), "New Year"), Ct))
            .Content.ReadFromJsonAsync<ClosureDayResponse>(Ct);
        var repairs = await client.PostAsJsonAsync(Url(_data.TenantA, "/closure-days"), new CreateClosureDayRequest(branch.Id, new DateOnly(2027, 1, 1), "Repairs"), Ct);
        var duplicate = await client.PostAsJsonAsync(Url(_data.TenantA, "/closure-days"), new CreateClosureDayRequest(null, new DateOnly(2027, 1, 1), "Again"), Ct);
        repairs.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        var january = await client.GetFromJsonAsync<List<ClosureDayResponse>>(Url(_data.TenantA, "/closure-days?from=2027-01-01&to=2027-01-31"), Ct);
        Assert.Equal(["New Year", "Repairs"], january!.Select(c => c.Name));

        var deleted = await client.DeleteAsync(Url(_data.TenantA, $"/closure-days/{newYear!.Id}"), Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        january = await client.GetFromJsonAsync<List<ClosureDayResponse>>(Url(_data.TenantA, "/closure-days?from=2027-01-01&to=2027-01-31"), Ct);
        Assert.Equal(["Repairs"], january!.Select(c => c.Name));
    }

    [Fact]
    public async Task Closure_days_of_another_clinic_are_neither_listed_nor_deletable()
    {
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        var closureB = Assert.Single((await ownerB.GetFromJsonAsync<List<ClosureDayResponse>>(Url(_data.TenantB, "/closure-days?from=2026-12-01&to=2026-12-31"), Ct))!);
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var listA = await ownerA.GetFromJsonAsync<List<ClosureDayResponse>>(Url(_data.TenantA, "/closure-days?from=2026-12-01&to=2026-12-31"), Ct);
        var delete = await ownerA.DeleteAsync(Url(_data.TenantA, $"/closure-days/{closureB.Id}"), Ct);

        Assert.DoesNotContain(listA!, c => c.Id == closureB.Id);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    private static Uri Url(Guid tenantId, string path) => new($"/api/v1/tenants/{tenantId}{path}", UriKind.Relative);
}
