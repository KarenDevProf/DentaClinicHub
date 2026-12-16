using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.Contracts.Staff;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Staff;

/// <summary>Task 2.4: weekly shifts of a doctor and exceptions (vacation, external busy) with UTC storage.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class DoctorScheduleApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private static Uri Url(Guid tenantId, string path) => new($"/api/v1/tenants/{tenantId}{path}", UriKind.Relative);

    private static async Task<Guid> MemberIdAsync(HttpClient client, Guid tenantId, string email)
    {
        var members = await client.GetFromJsonAsync<List<MemberResponse>>(Url(tenantId, "/members"), Ct);
        return members!.Single(m => m.Email == email).MembershipId;
    }

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();
    }

    /// <summary>Clinic A's branch opens Mon–Fri 09–13 and 14–19; the shared doctor is assigned to it.</summary>
    private async Task<(HttpClient Owner, Guid Doctor, Guid Branch)> SetUpAsync()
    {
        var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var branch = Assert.Single((await owner.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantA, "/branches"), Ct))!);
        List<OpeningIntervalDto> hours = [.. Enumerable.Range(1, 5).SelectMany(d => new[]
        {
            new OpeningIntervalDto(d, new TimeOnly(9, 0), new TimeOnly(13, 0)),
            new OpeningIntervalDto(d, new TimeOnly(14, 0), new TimeOnly(19, 0)),
        })];
        (await owner.PutAsJsonAsync(Url(_data.TenantA, $"/branches/{branch.Id}"), new SaveBranchRequest(branch.Name, null, null, null, null, hours), Ct)).EnsureSuccessStatusCode();

        var doctor = await MemberIdAsync(owner, _data.TenantA, "doctor@ab.test");
        (await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor}/profile"), new SaveEmployeeProfileRequest(null, null, [branch.Id], [], null), Ct)).EnsureSuccessStatusCode();
        return (owner, doctor, branch.Id);
    }

    [Fact]
    public async Task Owner_saves_a_week_and_the_rules_hold()
    {
        var (owner, doctor, branch) = await SetUpAsync();
        using var _ = owner;
        var url = Url(_data.TenantA, $"/members/{doctor}/schedule");

        var saved = await ReadAsync<DoctorScheduleResponse>(owner.PutAsJsonAsync(url, new SaveDoctorScheduleRequest(
        [
            new(branch, 3, new TimeOnly(14, 0), new TimeOnly(19, 0)),
            new(branch, 1, new TimeOnly(9, 0), new TimeOnly(18, 0)),
        ]), Ct));
        Assert.Equal([1, 3], saved.Shifts.Select(s => s.Day));
        Assert.Equal(saved.Shifts, (await owner.GetFromJsonAsync<DoctorScheduleResponse>(url, Ct))!.Shifts);

        var outside = await owner.PutAsJsonAsync(url, new SaveDoctorScheduleRequest([new(branch, 6, new TimeOnly(10, 0), new TimeOnly(12, 0))]), Ct);
        var overlap = await owner.PutAsJsonAsync(url, new SaveDoctorScheduleRequest(
            [new(branch, 2, new TimeOnly(9, 0), new TimeOnly(12, 0)), new(branch, 2, new TimeOnly(11, 0), new TimeOnly(13, 0))]), Ct);
        var badDay = await owner.PutAsJsonAsync(url, new SaveDoctorScheduleRequest([new(branch, 8, new TimeOnly(9, 0), new TimeOnly(12, 0))]), Ct);
        Assert.Equal("outsideOpeningHours", await CodeAsync(outside));
        Assert.Equal("overlap", await CodeAsync(overlap));
        Assert.Equal("invalid", await CodeAsync(badDay));

        // The branch cannot leave the profile while the doctor works there.
        var unassign = await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor}/profile"), new SaveEmployeeProfileRequest(null, null, [], [], null), Ct);
        Assert.Equal("hasShifts", await CodeAsync(unassign));

        // Clearing the week is allowed.
        Assert.Empty((await ReadAsync<DoctorScheduleResponse>(owner.PutAsJsonAsync(url, new SaveDoctorScheduleRequest([]), Ct))).Shifts);
    }

    [Fact]
    public async Task Shift_needs_an_assigned_branch_of_this_clinic_and_a_doctor()
    {
        var (owner, doctor, _) = await SetUpAsync();
        using var _owner = owner;
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        var branchB = Assert.Single((await ownerB.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantB, "/branches"), Ct))!).Id;
        var receptionist = await MemberIdAsync(owner, _data.TenantA, "reception@a.test");

        var foreign = await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor}/schedule"),
            new SaveDoctorScheduleRequest([new(branchB, 1, new TimeOnly(9, 0), new TimeOnly(12, 0))]), Ct);
        var notDoctor = await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{receptionist}/schedule"), new SaveDoctorScheduleRequest([]), Ct);

        Assert.Equal("notAssigned", await CodeAsync(foreign));
        Assert.Equal("notDoctor", await CodeAsync(notDoctor));

        // The doctor's schedule in clinic B is not reachable from clinic A.
        var doctorInB = await MemberIdAsync(ownerB, _data.TenantB, "doctor@ab.test");
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(Url(_data.TenantA, $"/members/{doctorInB}/schedule"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Exceptions_are_stored_in_utc_and_shown_in_clinic_time()
    {
        var (owner, doctor, _) = await SetUpAsync();
        using var _owner = owner;
        var url = Url(_data.TenantA, $"/members/{doctor}/schedule-exceptions");

        var vacation = await ReadAsync<ScheduleExceptionResponse>(owner.PostAsJsonAsync(url,
            new CreateScheduleExceptionRequest("Vacation", new DateTime(2027, 1, 10, 0, 0, 0), new DateTime(2027, 1, 17, 0, 0, 0), " Family trip "), Ct));
        Assert.Equal(new DateTimeOffset(2027, 1, 9, 20, 0, 0, TimeSpan.Zero), vacation.StartAtUtc);
        Assert.Equal(new DateTime(2027, 1, 10, 0, 0, 0), vacation.StartLocal);
        Assert.Equal("Asia/Yerevan", vacation.TimeZoneId);
        Assert.Equal("Family trip", vacation.Note);

        var overlap = await owner.PostAsJsonAsync(url, new CreateScheduleExceptionRequest("SickLeave", new DateTime(2027, 1, 16, 9, 0, 0), new DateTime(2027, 1, 18, 9, 0, 0), null), Ct);
        var details = await owner.PostAsJsonAsync(url, new CreateScheduleExceptionRequest("ExternalBusy", new DateTime(2027, 2, 1, 9, 0, 0), new DateTime(2027, 2, 1, 13, 0, 0), "Clinic X"), Ct);
        var kind = await owner.PostAsJsonAsync(url, new CreateScheduleExceptionRequest("2", new DateTime(2027, 2, 1, 9, 0, 0), new DateTime(2027, 2, 1, 13, 0, 0), null), Ct);
        Assert.Equal("overlap", await CodeAsync(overlap));
        Assert.Equal("invalid", await CodeAsync(details));
        Assert.Equal("invalid", await CodeAsync(kind));

        var january = (await owner.GetFromJsonAsync<List<ScheduleExceptionResponse>>(new Uri($"{url}?from=2027-01-01&to=2027-01-31", UriKind.Relative), Ct))!;
        var february = (await owner.GetFromJsonAsync<List<ScheduleExceptionResponse>>(new Uri($"{url}?from=2027-02-01&to=2027-02-28", UriKind.Relative), Ct))!;
        Assert.Equal([vacation.Id], january.Select(e => e.Id));
        Assert.Empty(february);
    }

    [Fact]
    public async Task Doctor_marks_own_external_busy_time_but_not_for_others()
    {
        var (owner, doctor, _) = await SetUpAsync();
        using var _owner = owner;
        using var self = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        using var receptionist = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var url = Url(_data.TenantA, $"/members/{doctor}/schedule-exceptions");
        var request = new CreateScheduleExceptionRequest("ExternalBusy", new DateTime(2027, 3, 1, 9, 0, 0), new DateTime(2027, 3, 1, 13, 0, 0), null);

        var own = await ReadAsync<ScheduleExceptionResponse>(self.PostAsJsonAsync(url, request, Ct));
        var details = await self.GetFromJsonAsync<MemberDetailsResponse>(Url(_data.TenantA, $"/members/{doctor}"), Ct);
        Assert.True(details!.CanEditTimeOff);
        Assert.False(details.CanEditProfile);

        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.PostAsJsonAsync(url, request, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.DeleteAsync(new Uri($"{url}/{own.Id}", UriKind.Relative), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await self.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor}/schedule"), new SaveDoctorScheduleRequest([]), Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await self.DeleteAsync(new Uri($"{url}/{own.Id}", UriKind.Relative), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await self.DeleteAsync(new Uri($"{url}/{own.Id}", UriKind.Relative), Ct)).StatusCode);
    }
}
