using DentClinicHub.Domain.Clinical;
using DentClinicHub.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class MedicalHistoryRevisionConfiguration : IEntityTypeConfiguration<MedicalHistoryRevision>
{
    public void Configure(EntityTypeBuilder<MedicalHistoryRevision> builder)
    {
        builder.ToTable("MedicalHistoryRevisions");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        // Encrypted base64 of up to ~14 000 characters of text: no fixed limit (the domain limits each field).
        builder.Property(r => r.ProtectedContent).IsRequired().IsUnicode(false).HasColumnType("varchar(max)")
            .Metadata.SetMaxLength(null);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.TenantId, r.PatientId, r.Version }).IsUnique();
    }
}
