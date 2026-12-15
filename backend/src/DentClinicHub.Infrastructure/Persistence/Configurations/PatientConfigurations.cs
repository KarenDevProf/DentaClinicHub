using DentClinicHub.Domain.Clinics;
using DentClinicHub.Domain.Patients;
using DentClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentClinicHub.Infrastructure.Persistence.Configurations;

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
