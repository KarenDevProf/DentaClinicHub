using System.Net;
using System.Net.Http.Json;
using DentaClinicHub.Contracts.Catalog;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.Contracts.Staff;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Clinics;

/// <summary>Task 2.6: the first-setup checklist follows the clinic's real data.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SetupStatusApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private static Uri Url(Guid tenantId, string path) => new($"/api/v1/tenants/{tenantId}{path}", UriKind.Relative);

    private static async Task<Dictionary<string, bool>> StepsAsync(HttpClient client, Guid tenantId)
    {
        var status = (await client.GetFromJsonAsync<SetupStatusResponse>(Url(tenantId, "/setup-status"), Ct))!;
        Assert.Equal(status.Steps.All(s => s.Done), status.IsComplete);
        return status.Steps.ToDictionary(s => s.Key, s => s.Done);
    }

    [Fact]
    public async Task Steps_turn_done_as_the_owner_fills_in_the_clinic()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        // Clinic A has a chair, an invited doctor and a priced service, but no details, hours or doctor shifts.
        var steps = await StepsAsync(owner, _data.TenantA);
        Assert.Equal(["clinicDetails", "branchHours", "chairs", "doctors", "doctorSchedules", "servicePrices"], steps.Keys);
        Assert.False(steps["clinicDetails"]);
        Assert.False(steps["branchHours"]);
        Assert.True(steps["chairs"]);
        Assert.True(steps["doctors"]);
        Assert.False(steps["doctorSchedules"]);
        Assert.True(steps["servicePrices"]);

        (await owner.PutAsJsonAsync(Url(_data.TenantA, "/clinic"), new UpdateClinicRequest(
            "Test Clinic A", "Test Clinic A LLC", "01234567", null, null, null, null, null, null, "hy-AM"), Ct)).EnsureSuccessStatusCode();
        var branch = (await owner.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantA, "/branches"), Ct))!.Single();
        (await owner.PutAsJsonAsync(Url(_data.TenantA, $"/branches/{branch.Id}"), new SaveBranchRequest(
            branch.Name, null, null, null, null, [new OpeningIntervalDto(1, new TimeOnly(9, 0), new TimeOnly(18, 0))]), Ct)).EnsureSuccessStatusCode();
        var doctor = (await owner.GetFromJsonAsync<List<MemberResponse>>(Url(_data.TenantA, "/members"), Ct))!.Single(m => m.Email == "doctor@ab.test");
        (await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor.MembershipId}/profile"), new SaveEmployeeProfileRequest(
            null, null, [branch.Id], [], null), Ct)).EnsureSuccessStatusCode();
        (await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor.MembershipId}/schedule"), new SaveDoctorScheduleRequest(
            [new DoctorShiftDto(branch.Id, 1, new TimeOnly(9, 0), new TimeOnly(13, 0))]), Ct)).EnsureSuccessStatusCode();

        steps = await StepsAsync(owner, _data.TenantA);
        Assert.All(steps.Values, Assert.True);

        // An archived service no longer counts: the step comes back.
        var service = (await owner.GetFromJsonAsync<List<ServiceResponse>>(Url(_data.TenantA, "/services"), Ct))!.Single();
        (await owner.PostAsync(Url(_data.TenantA, $"/services/{service.Id}/archive"), null, Ct)).EnsureSuccessStatusCode();
        Assert.False((await StepsAsync(owner, _data.TenantA))["servicePrices"]);
    }

    [Fact]
    public async Task Clinic_B_is_counted_on_its_own_data()
    {
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        (await ownerA.PutAsJsonAsync(Url(_data.TenantA, "/clinic"), new UpdateClinicRequest(
            "Test Clinic A", "Test Clinic A LLC", "01234567", null, null, null, null, null, null, "hy-AM"), Ct)).EnsureSuccessStatusCode();

        Assert.True((await StepsAsync(ownerA, _data.TenantA))["clinicDetails"]);
        Assert.False((await StepsAsync(ownerB, _data.TenantB))["clinicDetails"]);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.GetAsync(Url(_data.TenantB, "/setup-status"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Receptionist_sees_the_checklist()
    {
        using var receptionist = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var response = await receptionist.GetAsync(Url(_data.TenantA, "/setup-status"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
