using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("Appointments");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasAlternateKey(a => new { a.TenantId, a.Id });
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(a => a.Source).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(a => a.Reason).HasMaxLength(Appointment.ReasonMaxLength);
        builder.Property(a => a.CancelReason).HasMaxLength(AppointmentStatusChange.ReasonMaxLength);
        builder.Property(a => a.Notes).HasMaxLength(Appointment.NotesMaxLength);
        builder.ToTable(t => t.HasCheckConstraint("CK_Appointments_Interval", "[StartAtUtc] < [EndAtUtc]"));

        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.BranchId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DentalChair>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.BranchId, a.ChairId })
            .HasPrincipalKey(c => new { c.TenantId, c.BranchId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.DoctorId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.PatientId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Services).WithOne()
            .HasForeignKey(i => new { i.TenantId, i.AppointmentId })
            .HasPrincipalKey(a => new { a.TenantId, a.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Services).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Overlap checks read by resource and time; the calendar reads by branch, the card by patient.
        builder.HasIndex(a => new { a.TenantId, a.DoctorId, a.StartAtUtc }).IncludeProperties(a => new { a.EndAtUtc, a.Status });
        builder.HasIndex(a => new { a.TenantId, a.ChairId, a.StartAtUtc }).IncludeProperties(a => new { a.EndAtUtc, a.Status });
        builder.HasIndex(a => new { a.TenantId, a.BranchId, a.StartAtUtc });
        builder.HasIndex(a => new { a.TenantId, a.PatientId, a.StartAtUtc });
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class AppointmentServiceItemConfiguration : IEntityTypeConfiguration<AppointmentServiceItem>
{
    public void Configure(EntityTypeBuilder<AppointmentServiceItem> builder)
    {
        builder.ToTable("AppointmentServices");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.HasOne<DentalService>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.ServiceId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => new { i.TenantId, i.AppointmentId, i.SortOrder }).IsUnique();
    }
}

internal sealed class AppointmentStatusChangeConfiguration : IEntityTypeConfiguration<AppointmentStatusChange>
{
    public void Configure(EntityTypeBuilder<AppointmentStatusChange> builder)
    {
        builder.ToTable("AppointmentStatusHistory");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.FromStatus).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(c => c.ToStatus).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(c => c.Reason).HasMaxLength(AppointmentStatusChange.ReasonMaxLength);
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.AppointmentId })
            .HasPrincipalKey(a => new { a.TenantId, a.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.TenantId, c.AppointmentId, c.ChangedAtUtc });
    }
}
