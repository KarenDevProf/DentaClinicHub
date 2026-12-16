using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.UnitTests.Staff;

public class StaffDomainTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    [Fact]
    public void Profile_normalizes_colour_orders_specializations_and_replaces_branches()
    {
        var employee = new Employee(Tenant, Guid.CreateVersion7());
        Guid b1 = Guid.CreateVersion7(), b2 = Guid.CreateVersion7();

        employee.Update(" +374 10 123456 ", "  Chief doctor ", [b1, b2, b1], ["Surgery", "Therapy", "Surgery"], "#0ea5e9");
        Assert.Equal("+374 10 123456", employee.Phone);
        Assert.Equal("Chief doctor", employee.JobTitle);
        Assert.Equal("#0EA5E9", employee.CalendarColor);
        Assert.Equal(["Therapy", "Surgery"], employee.Specializations);
        Assert.Equal(2, employee.Branches.Count);

        employee.Update(null, "", [b2], [], null);
        Assert.Null(employee.Phone);
        Assert.Null(employee.JobTitle);
        Assert.Null(employee.CalendarColor);
        Assert.Empty(employee.Specializations);
        Assert.Equal([b2], employee.Branches.Select(b => b.BranchId));
    }

    [Theory]
    [InlineData("red", null, "calendarColor")]
    [InlineData("#12345", null, "calendarColor")]
    [InlineData(null, "Astrology", "specializations")]
    public void Bad_colour_or_unknown_specialization_is_rejected(string? color, string? specialization, string field)
    {
        var employee = new Employee(Tenant, Guid.CreateVersion7());

        var error = Assert.Throws<DomainValidationException>(() =>
            employee.Update(null, null, [], specialization is null ? [] : [specialization], color));

        Assert.Equal(field, error.Field);
        Assert.Equal(ValidationCodes.Invalid, error.Code);
    }

    [Fact]
    public void Disabled_member_is_enabled_and_keeps_at_least_one_role()
    {
        var membership = new TenantMembership(Tenant, Guid.CreateVersion7(), DateTimeOffset.UtcNow);
        var doctor = new Role(Tenant, RoleTemplates.Doctor, "Doctor", isSystem: true);
        var admin = new Role(Tenant, RoleTemplates.ClinicAdmin, "Admin", isSystem: true);

        Assert.Throws<DomainException>(membership.Enable);
        membership.Accept();
        membership.Disable();
        membership.Enable();
        Assert.Equal(MembershipStatus.Active, membership.Status);

        membership.SetRoles([doctor, admin]);
        membership.SetRoles([admin]);
        Assert.Equal([admin.Id], membership.Roles.Select(r => r.RoleId));
        Assert.Equal(ValidationCodes.Required, Assert.Throws<DomainValidationException>(() => membership.SetRoles([])).Code);
    }
}
