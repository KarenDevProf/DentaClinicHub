using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentaClinicHub.Infrastructure.Persistence.Configurations;

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees");

        // One profile per membership, keyed by it; the composite key also serves tenant-aware FKs.
        builder.HasKey(e => new { e.TenantId, e.MembershipId });
        builder.HasOne<TenantMembership>().WithOne()
            .HasForeignKey<Employee>(e => new { e.TenantId, e.MembershipId })
            .HasPrincipalKey<TenantMembership>(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.Phone).HasMaxLength(FieldRules.PhoneMaxLength);
        builder.Property(e => e.JobTitle).HasMaxLength(Employee.JobTitleMaxLength);
        builder.Property(e => e.CalendarColor).HasMaxLength(7).IsUnicode(false);
        builder.Ignore(e => e.Specializations);
        builder.PrimitiveCollection<List<string>>("_specializations").HasColumnName("Specializations").HasMaxLength(500);

        builder.HasMany(e => e.Branches).WithOne()
            .HasForeignKey(b => new { b.TenantId, b.MembershipId })
            .HasPrincipalKey(e => new { e.TenantId, e.MembershipId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Branches).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}

internal sealed class EmployeeBranchConfiguration : IEntityTypeConfiguration<EmployeeBranch>
{
    public void Configure(EntityTypeBuilder<EmployeeBranch> builder)
    {
        builder.ToTable("EmployeeBranches");
        builder.HasKey(b => new { b.TenantId, b.MembershipId, b.BranchId });
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(b => new { b.TenantId, b.BranchId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DoctorShiftConfiguration : IEntityTypeConfiguration<DoctorShift>
{
    public void Configure(EntityTypeBuilder<DoctorShift> builder)
    {
        builder.ToTable("DoctorShifts");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasIndex(s => new { s.TenantId, s.MembershipId, s.Day });

        // A shift needs the doctor's profile (where branches are assigned) and a branch of the same clinic.
        builder.HasOne<Employee>().WithMany()
            .HasForeignKey(s => new { s.TenantId, s.MembershipId })
            .HasPrincipalKey(e => new { e.TenantId, e.MembershipId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(s => new { s.TenantId, s.BranchId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DoctorScheduleExceptionConfiguration : IEntityTypeConfiguration<DoctorScheduleException>
{
    public void Configure(EntityTypeBuilder<DoctorScheduleException> builder)
    {
        builder.ToTable("DoctorScheduleExceptions");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => new { e.TenantId, e.MembershipId, e.StartAtUtc });
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Note).HasMaxLength(DoctorScheduleException.NoteMaxLength);
        builder.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.MembershipId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
