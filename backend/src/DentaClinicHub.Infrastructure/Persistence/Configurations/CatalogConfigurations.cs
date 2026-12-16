using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class ServiceCategoryConfiguration : IEntityTypeConfiguration<ServiceCategory>
{
    public void Configure(EntityTypeBuilder<ServiceCategory> builder)
    {
        builder.ToTable("ServiceCategories");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasAlternateKey(c => new { c.TenantId, c.Id });
        builder.Property(c => c.Code).HasMaxLength(32).IsUnicode(false);
        builder.Property(c => c.Name).HasMaxLength(FieldRules.ResourceNameMaxLength);
        builder.HasIndex(c => new { c.TenantId, c.Code }).IsUnique().HasFilter("[Code] IS NOT NULL");
        builder.HasIndex(c => new { c.TenantId, c.Name }).IsUnique().HasFilter("[Name] IS NOT NULL");
        builder.ToTable(t => t.HasCheckConstraint("CK_ServiceCategories_CodeOrName", "([Code] IS NULL AND [Name] IS NOT NULL) OR ([Code] IS NOT NULL AND [Name] IS NULL)"));
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class DentalServiceConfiguration : IEntityTypeConfiguration<DentalService>
{
    public void Configure(EntityTypeBuilder<DentalService> builder)
    {
        builder.ToTable("Services");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasAlternateKey(s => new { s.TenantId, s.Id });
        builder.Property(s => s.Name).HasMaxLength(FieldRules.NameMaxLength);
        builder.Property(s => s.Description).HasMaxLength(DentalService.DescriptionMaxLength);
        builder.Property(s => s.ClassificationCode).HasMaxLength(DentalService.CodeMaxLength);
        builder.Property(s => s.HealthServiceCode).HasMaxLength(DentalService.CodeMaxLength);
        builder.Property(s => s.ChartCondition).HasMaxLength(20).IsUnicode(false);
        builder.HasIndex(s => new { s.TenantId, s.Name }).IsUnique();
        builder.HasOne<ServiceCategory>().WithMany()
            .HasForeignKey(s => new { s.TenantId, s.CategoryId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(s => s.Doctors).WithOne()
            .HasForeignKey(d => new { d.TenantId, d.ServiceId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Doctors).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class ServiceDoctorConfiguration : IEntityTypeConfiguration<ServiceDoctor>
{
    public void Configure(EntityTypeBuilder<ServiceDoctor> builder)
    {
        builder.ToTable("ServiceDoctors");
        builder.HasKey(d => new { d.TenantId, d.ServiceId, d.MembershipId });
        builder.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(d => new { d.TenantId, d.MembershipId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ServicePriceConfiguration : IEntityTypeConfiguration<ServicePrice>
{
    public void Configure(EntityTypeBuilder<ServicePrice> builder)
    {
        builder.ToTable("ServicePrices");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Amount).HasPrecision(18, 2);
        builder.HasIndex(p => new { p.TenantId, p.ServiceId, p.BranchId, p.EffectiveFromUtc }).IsUnique();
        builder.HasOne<DentalService>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.ServiceId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.BranchId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
