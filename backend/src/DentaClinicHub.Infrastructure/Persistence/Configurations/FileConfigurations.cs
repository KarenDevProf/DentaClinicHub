using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Files;
using DentaClinicHub.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class PatientFileConfiguration : IEntityTypeConfiguration<PatientFile>
{
    public void Configure(EntityTypeBuilder<PatientFile> builder)
    {
        builder.ToTable("PatientFiles");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.ProtectedContent).IsRequired().IsUnicode(false).HasColumnType("varchar(max)").Metadata.SetMaxLength(null);
        builder.Property(f => f.ContentType).IsRequired().HasMaxLength(50).IsUnicode(false);
        builder.Property(f => f.Sha256).IsRequired().HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(f => f.StorageKey).IsRequired().HasMaxLength(200).IsUnicode(false);
        builder.Property(f => f.ScanSignature).HasMaxLength(PatientFile.SignatureMaxLength);
        builder.Property(f => f.WithdrawnReason).HasMaxLength(PatientFile.ReasonMaxLength);
        builder.Ignore(f => f.IsWithdrawn);
        builder.Ignore(f => f.IsAvailable);
        builder.HasIndex(f => f.StorageKey).IsUnique();
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(f => new { f.TenantId, f.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Encounter>().WithMany()
            .HasForeignKey(f => new { f.TenantId, f.EncounterId })
            .HasPrincipalKey(e => new { e.TenantId, e.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => new { f.TenantId, f.PatientId, f.UploadedAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class ClinicLogoConfiguration : IEntityTypeConfiguration<ClinicLogo>
{
    public void Configure(EntityTypeBuilder<ClinicLogo> builder)
    {
        builder.ToTable("ClinicLogos");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.ContentType).IsRequired().HasMaxLength(50).IsUnicode(false);
        builder.Property(l => l.StorageKey).IsRequired().HasMaxLength(200).IsUnicode(false);
        builder.HasIndex(l => l.StorageKey).IsUnique();
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.TenantId, l.UploadedAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}
