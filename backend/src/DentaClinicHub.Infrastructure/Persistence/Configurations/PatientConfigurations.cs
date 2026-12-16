using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> builder)
    {
        builder.ToTable("Patients");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasAlternateKey(p => new { p.TenantId, p.Id });
        builder.Property(p => p.FirstName).HasMaxLength(Patient.NameMaxLength);
        builder.Property(p => p.LastName).HasMaxLength(Patient.NameMaxLength);
        builder.Property(p => p.MiddleName).HasMaxLength(Patient.NameMaxLength);
        builder.Property(p => p.Gender).HasConversion<string>().HasMaxLength(16).IsUnicode(false);
        builder.Property(p => p.Source).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.Property(p => p.Phone).HasMaxLength(16).IsUnicode(false);
        builder.Property(p => p.PhoneDigits).HasMaxLength(16).IsUnicode(false);
        builder.Property(p => p.Email).HasMaxLength(FieldRules.EmailMaxLength);
        builder.Property(p => p.Address).HasMaxLength(FieldRules.AddressMaxLength);
        builder.Property(p => p.PreferredLanguage).HasMaxLength(8).IsUnicode(false);
        builder.Property(p => p.EmergencyContact).HasMaxLength(Patient.EmergencyContactMaxLength);
        builder.Property(p => p.PublicServicesNumberEncrypted).HasMaxLength(200).IsUnicode(false);
        builder.Property(p => p.SearchKey).HasMaxLength(Patient.NameMaxLength * 3 + 2).IsUnicode(false);
        builder.Ignore(p => p.FullName);

        // Spec 18: TenantId+PatientNumber and TenantId+Phone.
        builder.HasIndex(p => new { p.TenantId, p.PatientNumber }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.PhoneDigits });
        builder.HasIndex(p => new { p.TenantId, p.SearchKey });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class PatientGuardianConfiguration : IEntityTypeConfiguration<PatientGuardian>
{
    public void Configure(EntityTypeBuilder<PatientGuardian> builder)
    {
        builder.ToTable("PatientGuardians");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.HasAlternateKey(g => new { g.TenantId, g.Id });
        builder.Property(g => g.Name).HasMaxLength(Patient.NameMaxLength * 2);
        builder.Property(g => g.Phone).HasMaxLength(16).IsUnicode(false);
        builder.Property(g => g.Relationship).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.Property(g => g.AuthorityDocument).HasMaxLength(PatientGuardian.DocumentMaxLength);
        builder.Ignore(g => g.IsAuthorityConfirmed);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(g => new { g.TenantId, g.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(g => new { g.TenantId, g.GuardianPatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(g => new { g.TenantId, g.PatientId });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class PatientConsentConfiguration : IEntityTypeConfiguration<PatientConsent>
{
    public void Configure(EntityTypeBuilder<PatientConsent> builder)
    {
        builder.ToTable("PatientConsents");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasAlternateKey(c => new { c.TenantId, c.Id });
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.Property(c => c.Method).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.Property(c => c.TemplateVersion).HasMaxLength(64).IsUnicode(false);
        builder.Ignore(c => c.IsActive);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PatientGuardian>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.GuardianId })
            .HasPrincipalKey(g => new { g.TenantId, g.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.TenantId, c.PatientId, c.GivenAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class PatientNoteConfiguration : IEntityTypeConfiguration<PatientNote>
{
    public void Configure(EntityTypeBuilder<PatientNote> builder)
    {
        builder.ToTable("PatientNotes");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.Text).HasMaxLength(PatientNote.TextMaxLength);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(n => new { n.TenantId, n.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(n => new { n.TenantId, n.PatientId, n.CreatedAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class PatientRecallConfiguration : IEntityTypeConfiguration<PatientRecall>
{
    public void Configure(EntityTypeBuilder<PatientRecall> builder)
    {
        builder.ToTable("PatientRecalls");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Note).HasMaxLength(PatientRecall.NoteMaxLength);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Catalog.DentalService>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.ServiceId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Scheduling.Appointment>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.LastAppointmentId })
            .HasPrincipalKey(a => new { a.TenantId, a.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // One item per patient and service; the worklist reads by due date.
        builder.HasIndex(r => new { r.TenantId, r.PatientId, r.ServiceId }).IsUnique();
        builder.HasIndex(r => new { r.TenantId, r.DueAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}
