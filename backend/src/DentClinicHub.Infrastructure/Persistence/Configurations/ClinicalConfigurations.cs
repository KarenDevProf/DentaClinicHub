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

internal sealed class EncounterConfiguration : IEntityTypeConfiguration<Encounter>
{
    public void Configure(EntityTypeBuilder<Encounter> builder)
    {
        builder.ToTable("Encounters");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasAlternateKey(e => new { e.TenantId, e.Id });
        builder.HasOne<Domain.Scheduling.Appointment>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.AppointmentId })
            .HasPrincipalKey(a => new { a.TenantId, a.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.TenantId, e.AppointmentId }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.PatientId, e.StartedAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class ClinicalNoteConfiguration : IEntityTypeConfiguration<ClinicalNote>
{
    public void Configure(EntityTypeBuilder<ClinicalNote> builder)
    {
        builder.ToTable("ClinicalNotes");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.HasAlternateKey(n => new { n.TenantId, n.Id });
        builder.Property(n => n.ProtectedDraft).IsUnicode(false).HasColumnType("varchar(max)").Metadata.SetMaxLength(null);
        builder.HasOne<Encounter>().WithMany()
            .HasForeignKey(n => new { n.TenantId, n.EncounterId })
            .HasPrincipalKey(e => new { e.TenantId, e.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(n => new { n.TenantId, n.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(n => new { n.TenantId, n.EncounterId }).IsUnique();
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class ClinicalNoteRevisionConfiguration : IEntityTypeConfiguration<ClinicalNoteRevision>
{
    public void Configure(EntityTypeBuilder<ClinicalNoteRevision> builder)
    {
        builder.ToTable("ClinicalNoteRevisions");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.ProtectedContent).IsRequired().IsUnicode(false).HasColumnType("varchar(max)").Metadata.SetMaxLength(null);
        builder.Property(r => r.Reason).HasMaxLength(ClinicalNote.ReasonMaxLength);
        builder.HasOne<ClinicalNote>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.NoteId })
            .HasPrincipalKey(n => new { n.TenantId, n.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.TenantId, r.NoteId, r.Number }).IsUnique();
    }
}

internal sealed class ToothRecordConfiguration : IEntityTypeConfiguration<ToothRecord>
{
    public void Configure(EntityTypeBuilder<ToothRecord> builder)
    {
        builder.ToTable("ToothRecords");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.ProtectedContent).IsRequired().IsUnicode(false).HasColumnType("varchar(max)")
            .Metadata.SetMaxLength(null);
        builder.Property(r => r.Reason).HasMaxLength(ToothRecord.ReasonMaxLength);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Encounter>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.EncounterId })
            .HasPrincipalKey(e => new { e.TenantId, e.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.TenantId, r.PatientId, r.Tooth, r.Version }).IsUnique();
    }
}
