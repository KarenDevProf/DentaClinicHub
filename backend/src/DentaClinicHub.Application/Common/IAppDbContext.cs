using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Common;

/// <summary>
/// Data access for application services. Tenant-owned sets are filtered to <see cref="ITenantContext.TenantId"/>.
/// Do not call IgnoreQueryFilters outside the few documented places (membership lookup across tenants).
/// </summary>
public interface IAppDbContext
{
    DbSet<Tenant> Tenants { get; }

    DbSet<User> Users { get; }

    DbSet<TenantMembership> Memberships { get; }

    DbSet<Role> Roles { get; }

    DbSet<Branch> Branches { get; }

    DbSet<ClosureDay> ClosureDays { get; }

    DbSet<Room> Rooms { get; }

    DbSet<DentalChair> DentalChairs { get; }

    DbSet<Employee> Employees { get; }

    DbSet<DoctorShift> DoctorShifts { get; }

    DbSet<DoctorScheduleException> DoctorScheduleExceptions { get; }

    DbSet<ServiceCategory> ServiceCategories { get; }

    DbSet<DentalService> Services { get; }

    DbSet<ServicePrice> ServicePrices { get; }

    DbSet<Patient> Patients { get; }

    DbSet<PatientGuardian> PatientGuardians { get; }

    DbSet<PatientConsent> PatientConsents { get; }

    DbSet<PatientNote> PatientNotes { get; }

    DbSet<PatientRecall> PatientRecalls { get; }

    DbSet<Domain.Clinical.MedicalHistoryRevision> MedicalHistoryRevisions { get; }

    DbSet<Domain.Clinical.ToothRecord> ToothRecords { get; }

    DbSet<Domain.Clinical.Diagnosis> Diagnoses { get; }

    DbSet<Domain.Clinical.Procedure> Procedures { get; }

    DbSet<Domain.Clinical.TreatmentPlan> TreatmentPlans { get; }

    DbSet<Domain.Clinical.TreatmentPlanItem> TreatmentPlanItems { get; }

    DbSet<Domain.Clinical.TreatmentPlanChange> TreatmentPlanChanges { get; }

    DbSet<Domain.Files.PatientFile> PatientFiles { get; }

    DbSet<Domain.Files.ClinicLogo> ClinicLogos { get; }

    DbSet<Domain.Clinical.Encounter> Encounters { get; }

    DbSet<Domain.Clinical.ClinicalNote> ClinicalNotes { get; }

    DbSet<Domain.Clinical.ClinicalNoteRevision> ClinicalNoteRevisions { get; }

    DbSet<Appointment> Appointments { get; }

    DbSet<AppointmentServiceItem> AppointmentServices { get; }

    DbSet<AppointmentStatusChange> AppointmentStatusHistory { get; }

    DbSet<AuditLogEntry> AuditLog { get; }

    DbSet<OutboxMessage> OutboxMessages { get; }

    DbSet<OutboxDelivery> OutboxDeliveries { get; }

    DbSet<IdempotencyRecord> IdempotencyRecords { get; }

    DbSet<ImportBatch> ImportBatches { get; }

    DbSet<ImportRow> ImportRows { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
