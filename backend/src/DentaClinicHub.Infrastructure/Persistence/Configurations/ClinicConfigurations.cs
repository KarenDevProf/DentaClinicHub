using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("Branches");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.HasAlternateKey(b => new { b.TenantId, b.Id });
        builder.HasIndex(b => new { b.TenantId, b.Name });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(b => b.TenantId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(b => b.Name).HasMaxLength(FieldRules.NameMaxLength);
        builder.Property(b => b.Address).HasMaxLength(FieldRules.AddressMaxLength);
        builder.Property(b => b.City).HasMaxLength(FieldRules.CityMaxLength);
        builder.Property(b => b.Phone).HasMaxLength(FieldRules.PhoneMaxLength);
        builder.Property(b => b.TimeZoneId).HasMaxLength(64);

        // Weekly hours belong to the branch row (always read and written together), so they are a JSON column.
        // EF maps the backing list; the domain exposes it read-only.
        builder.Ignore(b => b.OpeningHours);
        builder.ComplexCollection<List<OpeningInterval>, OpeningInterval>("_openingHours", hours => hours.ToJson("OpeningHours"));
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class ClosureDayConfiguration : IEntityTypeConfiguration<ClosureDay>
{
    public void Configure(EntityTypeBuilder<ClosureDay> builder)
    {
        builder.ToTable("ClosureDays");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(FieldRules.NameMaxLength);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Tenant-aware FK: a closure can only point to a branch of the same clinic.
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.BranchId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.TenantId, c.Date });
        builder.HasIndex(c => new { c.TenantId, c.BranchId, c.Date }).IsUnique().HasFilter("[BranchId] IS NOT NULL");
        builder.HasIndex(c => new { c.TenantId, c.Date }).IsUnique().HasFilter("[BranchId] IS NULL").HasDatabaseName("IX_ClosureDays_TenantId_Date_AllBranches");
    }
}

internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("Rooms");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasAlternateKey(r => new { r.TenantId, r.Id });

        // Target for chairs: (TenantId, BranchId, Id) makes the chair's branch equal to its room's branch.
        builder.HasAlternateKey(r => new { r.TenantId, r.BranchId, r.Id });
        builder.Property(r => r.Name).HasMaxLength(FieldRules.ResourceNameMaxLength);
        builder.HasIndex(r => new { r.TenantId, r.BranchId, r.Name }).IsUnique();
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.BranchId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class DentalChairConfiguration : IEntityTypeConfiguration<DentalChair>
{
    public void Configure(EntityTypeBuilder<DentalChair> builder)
    {
        builder.ToTable("DentalChairs");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasAlternateKey(c => new { c.TenantId, c.Id });
        // Appointments reference the chair together with its branch, so a visit cannot sit in another branch's chair.
        builder.HasAlternateKey(c => new { c.TenantId, c.BranchId, c.Id });
        builder.Property(c => c.Name).HasMaxLength(FieldRules.ResourceNameMaxLength);
        builder.HasIndex(c => new { c.TenantId, c.BranchId, c.Name }).IsUnique();
        builder.HasOne<Room>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.BranchId, c.RoomId })
            .HasPrincipalKey(r => new { r.TenantId, r.BranchId, r.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}
