using System.Diagnostics;
using System.Linq.Expressions;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace DentaClinicHub.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext, TimeProvider clock)
    : DbContext(options), IAppDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<User> Users => Set<User>();

    public DbSet<TenantMembership> Memberships => Set<TenantMembership>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<ClosureDay> ClosureDays => Set<ClosureDay>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<DentalChair> DentalChairs => Set<DentalChair>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<DoctorShift> DoctorShifts => Set<DoctorShift>();

    public DbSet<DoctorScheduleException> DoctorScheduleExceptions => Set<DoctorScheduleException>();

    public DbSet<ServiceCategory> ServiceCategories => Set<ServiceCategory>();

    public DbSet<DentalService> Services => Set<DentalService>();

    public DbSet<ServicePrice> ServicePrices => Set<ServicePrice>();

    public DbSet<Patient> Patients => Set<Patient>();

    public DbSet<PatientGuardian> PatientGuardians => Set<PatientGuardian>();

    public DbSet<PatientConsent> PatientConsents => Set<PatientConsent>();

    public DbSet<PatientNote> PatientNotes => Set<PatientNote>();

    public DbSet<PatientRecall> PatientRecalls => Set<PatientRecall>();

    public DbSet<Domain.Clinical.MedicalHistoryRevision> MedicalHistoryRevisions => Set<Domain.Clinical.MedicalHistoryRevision>();

    public DbSet<Domain.Clinical.ToothRecord> ToothRecords => Set<Domain.Clinical.ToothRecord>();

    public DbSet<Domain.Clinical.Diagnosis> Diagnoses => Set<Domain.Clinical.Diagnosis>();

    public DbSet<Domain.Clinical.Procedure> Procedures => Set<Domain.Clinical.Procedure>();

    public DbSet<Domain.Clinical.TreatmentPlan> TreatmentPlans => Set<Domain.Clinical.TreatmentPlan>();

    public DbSet<Domain.Clinical.TreatmentPlanItem> TreatmentPlanItems => Set<Domain.Clinical.TreatmentPlanItem>();

    public DbSet<Domain.Clinical.TreatmentPlanChange> TreatmentPlanChanges => Set<Domain.Clinical.TreatmentPlanChange>();

    public DbSet<Domain.Files.PatientFile> PatientFiles => Set<Domain.Files.PatientFile>();

    public DbSet<Domain.Files.ClinicLogo> ClinicLogos => Set<Domain.Files.ClinicLogo>();

    public DbSet<Domain.Clinical.Encounter> Encounters => Set<Domain.Clinical.Encounter>();

    public DbSet<Domain.Clinical.ClinicalNote> ClinicalNotes => Set<Domain.Clinical.ClinicalNote>();

    public DbSet<Domain.Clinical.ClinicalNoteRevision> ClinicalNoteRevisions => Set<Domain.Clinical.ClinicalNoteRevision>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    public DbSet<AppointmentServiceItem> AppointmentServices => Set<AppointmentServiceItem>();

    public DbSet<AppointmentStatusChange> AppointmentStatusHistory => Set<AppointmentStatusChange>();

    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<OutboxDelivery> OutboxDeliveries => Set<OutboxDelivery>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();

    public DbSet<ImportRow> ImportRows => Set<ImportRow>();

    /// <summary>
    /// Used by the tenant query filters. Guid.Empty when no tenant is set, so nothing tenant-owned matches
    /// (fail closed). EF Core evaluates this per query, not once per model.
    /// </summary>
    private Guid CurrentTenantId => tenantContext.TenantId ?? Guid.Empty;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("dbo");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ApplyTenantFilters(modelBuilder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<string>().HaveMaxLength(400);
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(50);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        BeforeSave();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        BeforeSave();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ApplyTenantFilters(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType) || entityType.BaseType is not null)
            {
                continue;
            }

            // e => e.TenantId == this.CurrentTenantId
            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var body = Expression.Equal(
                Expression.Property(parameter, nameof(ITenantOwned.TenantId)),
                Expression.Property(Expression.Constant(this), nameof(CurrentTenantId)));
            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(Expression.Lambda(body, parameter));
        }
    }

    private void BeforeSave()
    {
        ChangeTracker.DetectChanges();
        var now = clock.GetUtcNow();
        var correlationId = Activity.Current?.TraceId.ToString();
        var audit = new List<AuditLogEntry>();

        foreach (var entry in ChangeTracker.Entries().ToList())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
            {
                continue;
            }

            if (entry.Entity is AuditLogEntry && entry.State != EntityState.Added)
            {
                throw new InvalidOperationException("Audit log is append-only.");
            }

            if (entry.Entity is ITenantOwned owned)
            {
                GuardTenant(entry, owned);
            }

            if (entry.Entity is IAuditable)
            {
                var tenantId = entry.Entity switch
                {
                    ITenantOwned o => o.TenantId,
                    Tenant t => t.Id,
                    _ => tenantContext.TenantId,
                };

                // Global entities (User) changed outside a tenant are not tenant-audited here; platform audit
                // comes with the Admin app (phase 7).
                if (tenantId is { } tid && tid != Guid.Empty)
                {
                    audit.Add(CreateAuditEntry(entry, tid, now, correlationId));
                }
            }
        }

        AuditLog.AddRange(audit);
    }

    private void GuardTenant(EntityEntry entry, ITenantOwned owned)
    {
        var current = tenantContext.TenantId
            ?? throw new TenantIsolationException($"Cannot save {entry.Metadata.ClrType.Name} without a tenant context.");

        if (owned.TenantId != current)
        {
            throw new TenantIsolationException($"Cannot save {entry.Metadata.ClrType.Name} of another tenant.");
        }

        if (entry.State == EntityState.Modified && entry.Property(nameof(ITenantOwned.TenantId)).IsModified)
        {
            throw new TenantIsolationException("TenantId cannot be changed.");
        }
    }

    private AuditLogEntry CreateAuditEntry(EntityEntry entry, Guid tenantId, DateTimeOffset now, string? correlationId)
    {
        var action = entry.State switch
        {
            EntityState.Added => "Created",
            EntityState.Deleted => "Deleted",
            _ => "Updated",
        };

        string? changed = null;
        if (entry.State == EntityState.Modified)
        {
            changed = string.Join(',', entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name));
        }

        var key = entry.Metadata.FindPrimaryKey()?.Properties
            .Select(p => entry.Property(p.Name).CurrentValue?.ToString())
            .FirstOrDefault();

        return new AuditLogEntry(tenantId, tenantContext.UserId, action, entry.Metadata.ClrType.Name, key, now, correlationId, changed);
    }
}

/// <summary>An attempt to read or write data of a tenant other than the current one.</summary>
public sealed class TenantIsolationException : Exception
{
    public TenantIsolationException()
    {
    }

    public TenantIsolationException(string message)
        : base(message)
    {
    }

    public TenantIsolationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
