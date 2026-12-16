using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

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

internal sealed class DiagnosisConfiguration : IEntityTypeConfiguration<Diagnosis>
{
    public void Configure(EntityTypeBuilder<Diagnosis> builder)
    {
        builder.ToTable("Diagnoses");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.ProtectedContent).IsRequired().IsUnicode(false).HasColumnType("varchar(max)").Metadata.SetMaxLength(null);
        builder.Property(d => d.WithdrawnReason).HasMaxLength(Diagnosis.ReasonMaxLength);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(d => new { d.TenantId, d.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Encounter>().WithMany()
            .HasForeignKey(d => new { d.TenantId, d.EncounterId })
            .HasPrincipalKey(e => new { e.TenantId, e.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class ProcedureConfiguration : IEntityTypeConfiguration<Procedure>
{
    public void Configure(EntityTypeBuilder<Procedure> builder)
    {
        builder.ToTable("Procedures");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Surfaces).IsRequired().HasMaxLength(100).IsUnicode(false);
        builder.Property(p => p.VoidReason).HasMaxLength(Procedure.ReasonMaxLength);
        builder.Ignore(p => p.SurfaceList);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Encounter>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.EncounterId })
            .HasPrincipalKey(e => new { e.TenantId, e.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Catalog.DentalService>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.ServiceId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Tenancy.TenantMembership>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.DoctorId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.TenantId, p.EncounterId });
        builder.HasIndex(p => new { p.TenantId, p.PatientId, p.PerformedAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class TreatmentPlanConfiguration : IEntityTypeConfiguration<TreatmentPlan>
{
    public void Configure(EntityTypeBuilder<TreatmentPlan> builder)
    {
        builder.ToTable("TreatmentPlans");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasAlternateKey(p => new { p.TenantId, p.Id });
        builder.Property(p => p.ProtectedContent).IsRequired().IsUnicode(false).HasColumnType("varchar(max)").Metadata.SetMaxLength(null);
        builder.Property(p => p.CancelReason).HasMaxLength(TreatmentPlan.ReasonMaxLength);
        builder.Ignore(p => p.IsEditable);
        builder.Ignore(p => p.IsActive);
        builder.Ignore(p => p.IsClosed);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Clinics.Branch>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.BranchId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.TenantId, p.PatientId, p.CreatedAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class TreatmentPlanItemConfiguration : IEntityTypeConfiguration<TreatmentPlanItem>
{
    public void Configure(EntityTypeBuilder<TreatmentPlanItem> builder)
    {
        builder.ToTable("TreatmentPlanItems");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Surfaces).IsRequired().HasMaxLength(100).IsUnicode(false);
        builder.Property(i => i.ProtectedDescription).IsUnicode(false).HasColumnType("varchar(max)").Metadata.SetMaxLength(null);
        builder.Property(i => i.Price).HasPrecision(18, 2);
        builder.Property(i => i.Discount).HasPrecision(18, 2);
        builder.Property(i => i.CancelReason).HasMaxLength(TreatmentPlan.ReasonMaxLength);
        builder.Ignore(i => i.SurfaceList);
        builder.Ignore(i => i.Total);
        builder.Ignore(i => i.IsOpen);
        builder.HasOne<TreatmentPlan>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.PlanId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.PatientId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Catalog.DentalService>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.ServiceId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Tenancy.TenantMembership>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.DoctorId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Scheduling.Appointment>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.AppointmentId })
            .HasPrincipalKey(a => new { a.TenantId, a.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.ProcedureId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => new { i.TenantId, i.PlanId, i.Sequence });
        builder.HasIndex(i => new { i.TenantId, i.ProcedureId });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class TreatmentPlanChangeConfiguration : IEntityTypeConfiguration<TreatmentPlanChange>
{
    public void Configure(EntityTypeBuilder<TreatmentPlanChange> builder)
    {
        builder.ToTable("TreatmentPlanChanges");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Action).IsRequired().HasMaxLength(30).IsUnicode(false);
        builder.Property(c => c.OldAmount).HasPrecision(18, 2);
        builder.Property(c => c.OldDiscount).HasPrecision(18, 2);
        builder.Property(c => c.NewAmount).HasPrecision(18, 2);
        builder.Property(c => c.NewDiscount).HasPrecision(18, 2);
        builder.Property(c => c.Reason).HasMaxLength(TreatmentPlan.ReasonMaxLength);
        builder.HasOne<TreatmentPlan>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.PlanId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.TenantId, c.PlanId, c.AtUtc });
    }
}

