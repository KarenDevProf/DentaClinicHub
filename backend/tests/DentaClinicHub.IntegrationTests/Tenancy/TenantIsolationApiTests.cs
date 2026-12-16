using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.IntegrationTests.Support;

namespace DentaClinicHub.IntegrationTests.Tenancy;

/// <summary>Phase 1 criterion: two clinics are fully isolated through the API.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class TenantIsolationApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    [Fact]
    public async Task Anonymous_request_is_401()
    {
        using var client = _data.Factory.CreateClientAs(null);

        var response = await client.GetAsync(Url(_data.TenantA), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Authenticated_but_unregistered_user_is_403()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.UnknownSubject);

        var response = await client.GetAsync(Url(_data.TenantA), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Owner_sees_own_clinic_with_all_permissions()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var tenant = await client.GetFromJsonAsync<TenantResponse>(Url(_data.TenantA), Ct);

        Assert.NotNull(tenant);
        Assert.Equal("Test Clinic A", tenant.Name);
        Assert.Equal("AMD", tenant.Currency);
        Assert.Equal(Permissions.TenantPermissions.Order(StringComparer.Ordinal), tenant.MyPermissions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/members")]
    [InlineData("/roles")]
    [InlineData("/audit-log")]
    [InlineData("/clinic")]
    [InlineData("/branches")]
    [InlineData("/closure-days?from=2026-01-01&to=2026-12-31")]
    [InlineData("/specializations")]
    [InlineData("/service-categories")]
    [InlineData("/services")]
    [InlineData("/setup-status")]
    [InlineData("/patients")]
    [InlineData("/appointments?from=2026-12-01T00:00:00Z&to=2026-12-02T00:00:00Z")]
    [InlineData("/calendar?branchId=00000000-0000-0000-0000-000000000001&from=2026-12-01&to=2026-12-02")]
    [InlineData("/availability?branchId=00000000-0000-0000-0000-000000000001&durationMinutes=30")]
    [InlineData("/recalls")]
    [InlineData("/imports/patients")]
    [InlineData("/imports/services")]
    [InlineData("/imports/appointments")]
    [InlineData("/imports/patients/template")]
    [InlineData("/patients/00000000-0000-0000-0000-000000000001/medical-history")]
    [InlineData("/patients/00000000-0000-0000-0000-000000000001/medical-alerts")]
    [InlineData("/patients/00000000-0000-0000-0000-000000000001/encounters")]
    [InlineData("/encounters/00000000-0000-0000-0000-000000000001")]
    [InlineData("/encounters/00000000-0000-0000-0000-000000000001/treatment")]
    [InlineData("/encounters/00000000-0000-0000-0000-000000000001/chart-changes")]
    [InlineData("/patients/00000000-0000-0000-0000-000000000001/dental-chart")]
    [InlineData("/patients/00000000-0000-0000-0000-000000000001/dental-chart/teeth/11/history")]
    [InlineData("/patients/00000000-0000-0000-0000-000000000001/treatment-plans")]
    [InlineData("/patients/00000000-0000-0000-0000-000000000001/files")]
    [InlineData("/files/00000000-0000-0000-0000-000000000001/content")]
    [InlineData("/clinic/logo/status")]
    [InlineData("/clinic/logo")]
    public async Task Owner_of_A_gets_404_for_every_route_of_B(string path)
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var response = await client.GetAsync(Url(_data.TenantB, path), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>Phase 4 acceptance: the reception works with the same patients but sees no clinical data.</summary>
    [Theory]
    [InlineData("/patients/{patient}/medical-history")]
    [InlineData("/patients/{patient}/medical-alerts")]
    [InlineData("/patients/{patient}/encounters")]
    [InlineData("/patients/{patient}/dental-chart")]
    [InlineData("/patients/{patient}/dental-chart/teeth/55/history")]
    [InlineData("/patients/{patient}/treatment-plans")]
    [InlineData("/patients/{patient}/files")]
    [InlineData("/files/{file}/content")]
    public async Task Receptionist_of_the_same_clinic_gets_403_for_clinical_data(string path)
    {
        Guid patient;
        Guid file;
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            file = await db.PatientFiles.Select(f => f.Id).SingleAsync(Ct);
            patient = await db.PatientFiles.Select(f => f.PatientId).SingleAsync(Ct);
        }

        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var response = await client.GetAsync(Url(_data.TenantA, path.Replace("{patient}", patient.ToString(), StringComparison.Ordinal)
            .Replace("{file}", file.ToString(), StringComparison.Ordinal)), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Foreign_clinic_and_nonexistent_clinic_look_the_same()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var foreign = await client.GetAsync(Url(_data.TenantB), Ct);
        var missing = await client.GetAsync(Url(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(missing.StatusCode, foreign.StatusCode);
        var foreignProblem = await foreign.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>(Ct);
        var missingProblem = await missing.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>(Ct);
        Assert.Equal(missingProblem?.Title, foreignProblem?.Title);
        Assert.Equal(missingProblem?.Detail, foreignProblem?.Detail);
    }

    [Fact]
    public async Task Members_of_A_contain_no_users_of_B()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var members = await client.GetFromJsonAsync<List<MemberResponse>>(Url(_data.TenantA, "/members"), Ct);

        Assert.NotNull(members);
        Assert.Contains(members, m => m.Email == "owner@a.test");
        Assert.Contains(members, m => m.Email == "doctor@ab.test");
        Assert.DoesNotContain(members, m => m.Email == "owner@b.test");
    }

    [Fact]
    public async Task Roles_of_A_are_the_default_templates_without_inventory()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var roles = await client.GetFromJsonAsync<List<RoleResponse>>(Url(_data.TenantA, "/roles"), Ct);

        Assert.NotNull(roles);
        Assert.Equal(RoleTemplates.All.Select(t => t.Code).Order(StringComparer.Ordinal), roles.Select(r => r.Code));
        Assert.DoesNotContain(roles.SelectMany(r => r.Permissions), p => p.StartsWith("Inventory.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Receptionist_without_audit_permission_gets_403()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var audit = await client.GetAsync(Url(_data.TenantA, "/audit-log"), Ct);
        var members = await client.GetAsync(Url(_data.TenantA, "/members"), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, audit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, members.StatusCode);
    }

    [Fact]
    public async Task Disabled_membership_has_no_access()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.DisabledInA);

        var response = await client.GetAsync(Url(_data.TenantA), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Doctor_in_two_clinics_sees_both_and_gets_doctor_permissions_in_each()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);

        var mine = await client.GetFromJsonAsync<List<MyTenantResponse>>(new Uri("/api/v1/me/tenants", UriKind.Relative), Ct);
        var inB = await client.GetFromJsonAsync<TenantResponse>(Url(_data.TenantB), Ct);

        Assert.NotNull(mine);
        Assert.Equal([_data.TenantA, _data.TenantB], mine.Select(t => t.TenantId).Order());
        Assert.All(mine, t => Assert.Equal([RoleTemplates.Doctor], t.Roles));
        Assert.NotNull(inB);
        Assert.Contains(Permissions.MedicalRecordsRead, inB.MyPermissions);
        Assert.DoesNotContain(Permissions.FinanceRefund, inB.MyPermissions);
    }

    [Fact]
    public async Task Owner_of_A_lists_only_clinic_A()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var mine = await client.GetFromJsonAsync<List<MyTenantResponse>>(new Uri("/api/v1/me/tenants", UriKind.Relative), Ct);

        Assert.NotNull(mine);
        Assert.Equal([_data.TenantA], mine.Select(t => t.TenantId));
    }

    [Fact]
    public async Task Audit_log_shows_only_own_clinic_events()
    {
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var audit = await client.GetFromJsonAsync<List<AuditLogEntryResponse>>(Url(_data.TenantA, "/audit-log?take=200"), Ct);

        Assert.NotNull(audit);
        Assert.Contains(audit, a => a.EntityType == nameof(Tenant) && a.Action == "Created" && a.EntityId == _data.TenantA.ToString());
        Assert.DoesNotContain(audit, a => a.EntityId == _data.TenantB.ToString());
        Assert.Contains(audit, a => a.EntityType == nameof(TenantMembership) && a.Action == "Updated" && a.ChangedProperties == "Status");
    }

    private static Uri Url(Guid tenantId, string path = "") => new($"/api/v1/tenants/{tenantId}{path}", UriKind.Relative);
}
