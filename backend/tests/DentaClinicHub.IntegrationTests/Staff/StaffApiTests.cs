using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.Contracts.Staff;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Staff;

/// <summary>Task 2.3: roles, disabling and restoring access, last-owner protection, employee profile.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class StaffApiTests(SqlServerFixture sql) : IAsyncLifetime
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

    private static async Task<MemberDetailsResponse> ReadAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MemberDetailsResponse>(Ct))!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();
    }

    [Fact]
    public async Task Owner_changes_roles_and_the_member_gets_the_new_permissions()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var receptionist = await MemberIdAsync(owner, _data.TenantA, "reception@a.test");

        var details = await ReadAsync(owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{receptionist}/roles"),
            new SetMemberRolesRequest([RoleTemplates.Receptionist, RoleTemplates.Accountant]), Ct));

        Assert.Equal([RoleTemplates.Accountant, RoleTemplates.Receptionist], details.Roles);
        Assert.True(details.CanManage);
        Assert.False(details.IsDoctor);

        using var member = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var tenant = await member.GetFromJsonAsync<TenantResponse>(Url(_data.TenantA, ""), Ct);
        Assert.Contains(Permissions.FinanceRead, tenant!.MyPermissions);

        var unknown = await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{receptionist}/roles"), new SetMemberRolesRequest(["Janitor"]), Ct);
        var none = await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{receptionist}/roles"), new SetMemberRolesRequest([]), Ct);
        Assert.Equal("invalid", await CodeAsync(unknown));
        Assert.Equal("required", await CodeAsync(none));
    }

    [Fact]
    public async Task Admin_cannot_change_the_owner_or_hand_out_permissions_they_do_not_have()
    {
        using var admin = _data.Factory.CreateClientAs(TwoClinicsDatabase.AdminA);
        var owner = await MemberIdAsync(admin, _data.TenantA, "owner@a.test");
        var receptionist = await MemberIdAsync(admin, _data.TenantA, "reception@a.test");

        var ownerDetails = await admin.GetFromJsonAsync<MemberDetailsResponse>(Url(_data.TenantA, $"/members/{owner}"), Ct);
        Assert.False(ownerDetails!.CanManage);

        var demote = await admin.PutAsJsonAsync(Url(_data.TenantA, $"/members/{owner}/roles"), new SetMemberRolesRequest([RoleTemplates.Receptionist]), Ct);
        var disable = await admin.PostAsync(Url(_data.TenantA, $"/members/{owner}/disable"), null, Ct);
        var escalate = await admin.PutAsJsonAsync(Url(_data.TenantA, $"/members/{receptionist}/roles"), new SetMemberRolesRequest([RoleTemplates.ClinicOwner]), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, demote.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, disable.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, escalate.StatusCode);

        // A role within the admin's own permissions is fine.
        var ok = await ReadAsync(admin.PutAsJsonAsync(Url(_data.TenantA, $"/members/{receptionist}/roles"), new SetMemberRolesRequest([RoleTemplates.ClinicAdmin]), Ct));
        Assert.Equal([RoleTemplates.ClinicAdmin], ok.Roles);

        // The work profile grants nothing: Employees.Manage is enough, also for a doctor with medical permissions.
        var doctor = await MemberIdAsync(admin, _data.TenantA, "doctor@ab.test");
        var profile = await ReadAsync(admin.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor}/profile"), new SaveEmployeeProfileRequest("+374 10 1", null, [], ["Surgery"], null), Ct));
        Assert.False(profile.CanManage);
        Assert.True(profile.CanEditProfile);
        Assert.Equal(["Surgery"], profile.Profile.Specializations);
    }

    [Fact]
    public async Task Clinic_always_keeps_an_active_owner_and_nobody_disables_themselves()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var self = await MemberIdAsync(owner, _data.TenantA, "owner@a.test");
        var admin = await MemberIdAsync(owner, _data.TenantA, "admin@a.test");

        var stepDown = await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{self}/roles"), new SetMemberRolesRequest([RoleTemplates.ClinicAdmin]), Ct);
        var disableSelf = await owner.PostAsync(Url(_data.TenantA, $"/members/{self}/disable"), null, Ct);
        Assert.Equal("lastOwner", await CodeAsync(stepDown));
        Assert.Equal("self", await CodeAsync(disableSelf));

        // With a second owner the first one may step down.
        await ReadAsync(owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{admin}/roles"), new SetMemberRolesRequest([RoleTemplates.ClinicOwner]), Ct));
        var details = await ReadAsync(owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{self}/roles"), new SetMemberRolesRequest([RoleTemplates.ClinicAdmin]), Ct));
        Assert.Equal([RoleTemplates.ClinicAdmin], details.Roles);
        Assert.True(details.IsSelf);

        // Now the former admin is the only owner and cannot be disabled by anyone.
        using var newOwner = _data.Factory.CreateClientAs(TwoClinicsDatabase.AdminA);
        var demoteLast = await newOwner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{admin}/roles"), new SetMemberRolesRequest([RoleTemplates.Doctor]), Ct);
        Assert.Equal("lastOwner", await CodeAsync(demoteLast));
    }

    [Fact]
    public async Task Disabled_member_loses_access_at_once_and_gets_it_back()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        using var member = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var receptionist = await MemberIdAsync(owner, _data.TenantA, "reception@a.test");

        var disabled = await ReadAsync(owner.PostAsync(Url(_data.TenantA, $"/members/{receptionist}/disable"), null, Ct));
        Assert.Equal("Disabled", disabled.Status);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync(Url(_data.TenantA, ""), Ct)).StatusCode);

        var enabled = await ReadAsync(owner.PostAsync(Url(_data.TenantA, $"/members/{receptionist}/enable"), null, Ct));
        Assert.Equal("Active", enabled.Status);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(Url(_data.TenantA, ""), Ct)).StatusCode);

        using var receptionClient = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var forbidden = await receptionClient.PostAsync(Url(_data.TenantA, $"/members/{receptionist}/disable"), null, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Doctor_profile_has_branches_specializations_and_colour()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var doctor = await MemberIdAsync(owner, _data.TenantA, "doctor@ab.test");
        var branchA = Assert.Single((await owner.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantA, "/branches"), Ct))!).Id;
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        var branchB = Assert.Single((await ownerB.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantB, "/branches"), Ct))!).Id;

        var specializations = await owner.GetFromJsonAsync<List<string>>(Url(_data.TenantA, "/specializations"), Ct);
        Assert.Contains("Orthodontics", specializations!);

        var empty = await owner.GetFromJsonAsync<MemberDetailsResponse>(Url(_data.TenantA, $"/members/{doctor}"), Ct);
        Assert.True(empty!.IsDoctor);
        Assert.Empty(empty.Profile.BranchIds);

        var saved = await ReadAsync(owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor}/profile"),
            new SaveEmployeeProfileRequest("+374 91 000000", "Therapist", [branchA], ["Endodontics", "Therapy"], "#22c55e"), Ct));
        Assert.Equal([branchA], saved.Profile.BranchIds);
        Assert.Equal(["Therapy", "Endodontics"], saved.Profile.Specializations);
        Assert.Equal("#22C55E", saved.Profile.CalendarColor);

        // A branch of another clinic is just an unknown branch.
        var foreign = await owner.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor}/profile"),
            new SaveEmployeeProfileRequest(null, null, [branchB], [], null), Ct);
        Assert.Equal("invalid", await CodeAsync(foreign));

        // The same doctor in clinic B has a separate, empty profile.
        var doctorInB = await MemberIdAsync(ownerB, _data.TenantB, "doctor@ab.test");
        var profileB = await ownerB.GetFromJsonAsync<MemberDetailsResponse>(Url(_data.TenantB, $"/members/{doctorInB}"), Ct);
        Assert.Null(profileB!.Profile.Phone);

        // Readers see the profile but cannot change it.
        using var receptionist = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var read = await receptionist.GetFromJsonAsync<MemberDetailsResponse>(Url(_data.TenantA, $"/members/{doctor}"), Ct);
        Assert.Equal("+374 91 000000", read!.Profile.Phone);
        Assert.False(read.CanManage);
        var write = await receptionist.PutAsJsonAsync(Url(_data.TenantA, $"/members/{doctor}/profile"), new SaveEmployeeProfileRequest(null, null, [], [], null), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    [Fact]
    public async Task Member_of_another_clinic_is_404()
    {
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        var memberOfB = await MemberIdAsync(ownerB, _data.TenantB, "owner@b.test");
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.GetAsync(Url(_data.TenantA, $"/members/{memberOfB}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.PostAsync(Url(_data.TenantA, $"/members/{memberOfB}/disable"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerA.GetAsync(Url(_data.TenantB, $"/members/{memberOfB}"), Ct)).StatusCode);
    }
}
