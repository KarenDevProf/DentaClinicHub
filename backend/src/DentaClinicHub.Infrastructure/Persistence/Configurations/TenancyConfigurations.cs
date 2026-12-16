using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("Tenants");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(Tenant.NameMaxLength);
        builder.Property(t => t.DefaultLocale).HasMaxLength(10);
        builder.Property(t => t.TimeZoneId).HasMaxLength(64);
        builder.Property(t => t.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(t => t.LegalName).HasMaxLength(Tenant.NameMaxLength);
        builder.Property(t => t.TaxNumber).HasMaxLength(8);
        builder.Property(t => t.RegistrationNumber).HasMaxLength(FieldRules.RegistrationNumberMaxLength);
        builder.Property(t => t.Phone).HasMaxLength(FieldRules.PhoneMaxLength);
        builder.Property(t => t.Email).HasMaxLength(FieldRules.EmailMaxLength);
        builder.Property(t => t.Website).HasMaxLength(FieldRules.WebsiteMaxLength);
        builder.Property(t => t.Address).HasMaxLength(FieldRules.AddressMaxLength);
        builder.Property(t => t.City).HasMaxLength(FieldRules.CityMaxLength);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Email).HasMaxLength(User.EmailMaxLength);
        builder.Property(u => u.DisplayName).HasMaxLength(User.DisplayNameMaxLength);
        builder.Property(u => u.IdentityIssuer).HasMaxLength(300);
        builder.Property(u => u.IdentitySubject).HasMaxLength(200);
        builder.HasIndex(u => u.Email).IsUnique();
        builder.HasIndex(u => new { u.IdentityIssuer, u.IdentitySubject })
            .IsUnique()
            .HasFilter("[IdentityIssuer] IS NOT NULL AND [IdentitySubject] IS NOT NULL");
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class TenantMembershipConfiguration : IEntityTypeConfiguration<TenantMembership>
{
    public void Configure(EntityTypeBuilder<TenantMembership> builder)
    {
        builder.ToTable("TenantMemberships");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();

        // Target for tenant-aware composite foreign keys: (TenantId, Id).
        builder.HasAlternateKey(m => new { m.TenantId, m.Id });
        builder.HasIndex(m => new { m.TenantId, m.UserId }).IsUnique();
        builder.HasIndex(m => m.UserId);

        builder.HasOne<Tenant>().WithMany().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(m => m.Roles).WithOne()
            .HasForeignKey(r => new { r.TenantId, r.MembershipId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(m => m.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(m => m.IsActive);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class MembershipRoleConfiguration : IEntityTypeConfiguration<MembershipRole>
{
    public void Configure(EntityTypeBuilder<MembershipRole> builder)
    {
        builder.ToTable("UserRoles");
        builder.HasKey(r => new { r.TenantId, r.MembershipId, r.RoleId });

        // Composite FK makes it impossible at database level to give a membership a role of another tenant.
        builder.HasOne<Role>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.RoleId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Roles");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasAlternateKey(r => new { r.TenantId, r.Id });
        builder.Property(r => r.Code).HasMaxLength(Role.CodeMaxLength);
        builder.Property(r => r.Name).HasMaxLength(Role.NameMaxLength);
        builder.HasIndex(r => new { r.TenantId, r.Code }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(r => r.Permissions).WithOne()
            .HasForeignKey(p => new { p.TenantId, p.RoleId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("RolePermissions");
        builder.HasKey(p => new { p.TenantId, p.RoleId, p.Permission });
        builder.Property(p => p.Permission).HasMaxLength(RolePermission.PermissionMaxLength);
    }
}
