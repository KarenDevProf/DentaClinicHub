using System.Net;
using System.Net.Http.Json;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Tenancy;

/// <summary>Staff invitation: invite by email, the person signs in and accepts.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class InvitationTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    [Fact]
    public async Task Owner_invites_a_doctor_who_accepts_and_gets_access()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var invite = await owner.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("New.Doctor@A.test", "New Doctor", [RoleTemplates.Doctor]), Ct);
        invite.EnsureSuccessStatusCode();
        var invitation = await invite.Content.ReadFromJsonAsync<InvitationResponse>(Ct);

        Assert.NotNull(invitation);
        Assert.Equal("Invited", invitation.Status);
        Assert.True(invitation.AccountCreated);
        Assert.True(invitation.SetupEmailSent);

        using var doctor = _data.Factory.CreateClientAs(FakeIdentityProviderAdmin.SubjectFor("new.doctor@a.test"));

        // Before accepting: no access, but the invitation is listed.
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Tenant(_data.TenantA), Ct)).StatusCode);
        var pending = await doctor.GetFromJsonAsync<List<PendingInvitationResponse>>(new Uri("/api/v1/me/invitations", UriKind.Relative), Ct);
        Assert.Equal([_data.TenantA], pending!.Select(p => p.TenantId));

        var accept = await doctor.PostAsync(new Uri($"/api/v1/me/invitations/{_data.TenantA}/accept", UriKind.Relative), null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, accept.StatusCode);

        var tenant = await doctor.GetFromJsonAsync<TenantResponse>(Tenant(_data.TenantA), Ct);
        Assert.Contains(Permissions.MedicalRecordsRead, tenant!.MyPermissions);
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Tenant(_data.TenantB), Ct)).StatusCode);
    }

    [Fact]
    public async Task Receptionist_cannot_invite()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var response = await client.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("x@a.test", "X", [RoleTemplates.Receptionist]), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_cannot_hand_out_permissions_they_do_not_have()
    {
        using var admin = _data.Factory.CreateClientAs(TwoClinicsDatabase.AdminA);

        // Doctor role includes MedicalRecords.*, which a clinic admin does not have.
        var doctor = await admin.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("d2@a.test", "D2", [RoleTemplates.Doctor]), Ct);
        var owner = await admin.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("o2@a.test", "O2", [RoleTemplates.ClinicOwner]), Ct);
        var receptionist = await admin.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("r2@a.test", "R2", [RoleTemplates.Receptionist]), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, doctor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, owner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, receptionist.StatusCode);
    }

    [Fact]
    public async Task Unknown_role_or_no_role_is_400()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var unknown = await owner.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("u@a.test", "U", ["Janitor"]), Ct);
        var none = await owner.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("u@a.test", "U", []), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
    }

    [Fact]
    public async Task Inviting_an_active_member_is_409()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var response = await owner.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("reception@a.test", "Receptionist A", [RoleTemplates.Receptionist]), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Doctor_of_B_invited_to_A_keeps_one_account_and_needs_no_new_setup_email()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var response = await owner.PostAsJsonAsync(Members(_data.TenantA), new InviteMemberRequest("owner@b.test", "Owner B", [RoleTemplates.Receptionist]), Ct);
        var invitation = await response.Content.ReadFromJsonAsync<InvitationResponse>(Ct);

        Assert.NotNull(invitation);
        Assert.False(invitation.AccountCreated);
        Assert.False(invitation.SetupEmailSent);

        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        var accept = await ownerB.PostAsync(new Uri($"/api/v1/me/invitations/{_data.TenantA}/accept", UriKind.Relative), null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, accept.StatusCode);
    }

    [Fact]
    public async Task Cannot_invite_into_or_accept_for_a_foreign_clinic()
    {
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var invite = await ownerA.PostAsJsonAsync(Members(_data.TenantB), new InviteMemberRequest("z@b.test", "Z", [RoleTemplates.Receptionist]), Ct);
        var accept = await ownerA.PostAsync(new Uri($"/api/v1/me/invitations/{_data.TenantB}/accept", UriKind.Relative), null, Ct);

        Assert.Equal(HttpStatusCode.NotFound, invite.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, accept.StatusCode);
    }

    private static Uri Members(Guid tenantId) => new($"/api/v1/tenants/{tenantId}/members/invitations", UriKind.Relative);

    private static Uri Tenant(Guid tenantId) => new($"/api/v1/tenants/{tenantId}", UriKind.Relative);
}
