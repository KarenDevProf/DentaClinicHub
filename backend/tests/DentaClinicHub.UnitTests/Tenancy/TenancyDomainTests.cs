using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.UnitTests.Tenancy;

public class TenancyDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Role_templates_use_only_known_permissions_and_no_inventory()
    {
        var all = RoleTemplates.All.SelectMany(t => t.Permissions).ToList();

        Assert.All(all, p => Assert.True(Permissions.IsTenantPermission(p), p));
        Assert.DoesNotContain(all, p => p.StartsWith("Inventory.", StringComparison.Ordinal));
        Assert.DoesNotContain(Permissions.MarketplaceApprove, all);
    }

    [Fact]
    public void Owner_template_has_every_tenant_permission()
    {
        var owner = RoleTemplates.All.Single(t => t.Code == RoleTemplates.ClinicOwner);

        Assert.Equal(Permissions.TenantPermissions.Order(StringComparer.Ordinal), owner.Permissions.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(RoleTemplates.ClinicAdmin)]
    [InlineData(RoleTemplates.Receptionist)]
    [InlineData(RoleTemplates.Accountant)]
    public void Administrative_roles_have_no_medical_access_by_default(string code)
    {
        var template = RoleTemplates.All.Single(t => t.Code == code);

        Assert.DoesNotContain(template.Permissions, p => p.StartsWith("MedicalRecords.", StringComparison.Ordinal));
    }

    [Fact]
    public void Role_rejects_unknown_permission()
    {
        var role = new Role(Guid.NewGuid(), "Custom", "Custom", isSystem: false);

        Assert.Throws<DomainException>(() => role.Grant("Inventory.Manage"));
    }

    [Fact]
    public void Membership_cannot_get_a_role_of_another_tenant()
    {
        var membership = new TenantMembership(Guid.NewGuid(), Guid.NewGuid(), Now);
        var foreignRole = new Role(Guid.NewGuid(), "Doctor", "Doctor", isSystem: true);

        Assert.Throws<DomainException>(() => membership.AssignRole(foreignRole));
    }

    [Fact]
    public void Assigning_the_same_role_twice_is_idempotent()
    {
        var tenantId = Guid.NewGuid();
        var membership = new TenantMembership(tenantId, Guid.NewGuid(), Now);
        var role = new Role(tenantId, "Doctor", "Doctor", isSystem: true);

        membership.AssignRole(role);
        membership.AssignRole(role);

        Assert.Single(membership.Roles);
    }

    [Fact]
    public void Disabled_membership_cannot_be_reactivated_directly()
    {
        var membership = new TenantMembership(Guid.NewGuid(), Guid.NewGuid(), Now);
        membership.Activate();
        membership.Disable();

        Assert.Throws<DomainException>(membership.Activate);
    }

    [Fact]
    public void New_tenant_is_pending_with_armenian_defaults()
    {
        var tenant = new Tenant("  Demo Clinic  ", Now);

        Assert.Equal("Demo Clinic", tenant.Name);
        Assert.Equal(TenantStatus.PendingActivation, tenant.Status);
        Assert.Equal("hy-AM", tenant.DefaultLocale);
        Assert.Equal("AMD", tenant.Currency);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Tenant_name_is_required(string name)
    {
        Assert.Throws<DomainException>(() => new Tenant(name, Now));
    }

    [Fact]
    public void Email_is_normalized()
    {
        var user = new User("  Doctor@Clinic.TEST ", "Doctor", Now);

        Assert.Equal("doctor@clinic.test", user.Email);
    }

    [Fact]
    public void User_cannot_be_relinked_to_another_identity()
    {
        var user = new User("a@b.test", "A", Now);
        user.LinkIdentity("https://idp", "sub-1");

        user.LinkIdentity("https://idp", "sub-1");
        Assert.Throws<DomainException>(() => user.LinkIdentity("https://idp", "sub-2"));
    }
}

public class MembershipInvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void New_membership_is_an_invitation_that_can_be_accepted_once()
    {
        var membership = new TenantMembership(Guid.NewGuid(), Guid.NewGuid(), Now);

        membership.Accept();

        Assert.Equal(MembershipStatus.Active, membership.Status);
        Assert.Throws<DomainException>(membership.Accept);
    }

    [Fact]
    public void Active_member_cannot_be_invited_again_but_disabled_member_can()
    {
        var membership = new TenantMembership(Guid.NewGuid(), Guid.NewGuid(), Now);
        membership.Accept();

        Assert.Throws<DomainException>(membership.Reinvite);

        membership.Disable();
        membership.Reinvite();
        Assert.Equal(MembershipStatus.Invited, membership.Status);
    }
}
