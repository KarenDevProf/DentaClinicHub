using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Tenancy;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Files;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Support;

/// <summary>
/// A migrated database with two fictional clinics, A and B, plus one doctor who works in both.
/// Created once per test class through the real API composition root.
/// </summary>
public sealed class TwoClinicsDatabase : IAsyncLifetime
{
    private readonly SqlServerFixture _sql;

    public TwoClinicsDatabase(SqlServerFixture sql)
    {
        _sql = sql;
        ConnectionString = sql.DatabaseConnectionString("dch_" + Guid.NewGuid().ToString("N")[..12]);
    }

    public string ConnectionString { get; }

    internal ApiFactory Factory { get; private set; } = null!;

    public Guid TenantA { get; private set; }

    public Guid TenantB { get; private set; }

    public const string OwnerA = "owner-a";
    public const string ReceptionistA = "reception-a";
    public const string OwnerB = "owner-b";
    public const string SharedDoctor = "doctor-ab";
    public const string DisabledInA = "disabled-a";
    public const string AdminA = "admin-a";
    public const string UnknownSubject = "nobody";

    public async ValueTask InitializeAsync()
    {
        Factory = new ApiFactory(ConnectionString);
        await using var scope = Factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var ct = TestContext.Current.CancellationToken;

        await sp.GetRequiredService<DatabaseMigrator>().MigrateAsync(ct);

        var provisioning = sp.GetRequiredService<TenantProvisioningService>();
        TenantA = await provisioning.CreateTenantAsync("Test Clinic A", "owner@a.test", "Owner A", true, ct);
        TenantB = await provisioning.CreateTenantAsync("Test Clinic B", "owner@b.test", "Owner B", true, ct);
        await provisioning.AddMemberAsync(TenantA, "reception@a.test", "Receptionist A", [RoleTemplates.Receptionist], ct);
        await provisioning.AddMemberAsync(TenantA, "doctor@ab.test", "Doctor AB", [RoleTemplates.Doctor], ct);
        await provisioning.AddMemberAsync(TenantB, "doctor@ab.test", "Doctor AB", [RoleTemplates.Doctor], ct);
        await provisioning.AddMemberAsync(TenantA, "disabled@a.test", "Disabled A", [RoleTemplates.ClinicAdmin], ct);
        await provisioning.AddMemberAsync(TenantA, "admin@a.test", "Admin A", [RoleTemplates.ClinicAdmin], ct);

        var db = sp.GetRequiredService<AppDbContext>();
        await LinkAsync(db, "owner@a.test", OwnerA, ct);
        await LinkAsync(db, "owner@b.test", OwnerB, ct);
        await LinkAsync(db, "reception@a.test", ReceptionistA, ct);
        await LinkAsync(db, "doctor@ab.test", SharedDoctor, ct);
        await LinkAsync(db, "disabled@a.test", DisabledInA, ct);
        await LinkAsync(db, "admin@a.test", AdminA, ct);

        var tenantContext = sp.GetRequiredService<ITenantContext>();
        using (tenantContext.UseTenant(TenantA))
        {
            var disabledUserId = await db.Users.Where(u => u.Email == "disabled@a.test").Select(u => u.Id).SingleAsync(ct);
            var membership = await db.Memberships.SingleAsync(m => m.UserId == disabledUserId, ct);
            membership.Disable();
            db.IdempotencyRecords.Add(new IdempotencyRecord(TenantA, "key-1", new string('a', 64), DateTimeOffset.UtcNow, TimeSpan.FromHours(24)));
            db.ClosureDays.Add(new ClosureDay(TenantA, null, new DateOnly(2026, 12, 31), "New Year's Eve"));
            var branchA = await db.Branches.SingleAsync(ct);
            var roomA = new Room(TenantA, branchA.Id, "Room 1", RoomKind.Treatment, 0);
            db.Rooms.Add(roomA);
            db.DentalChairs.Add(new DentalChair(TenantA, branchA.Id, roomA.Id, "Chair 1", 0));
            await AddOwnerProfileAsync(db, TenantA, "owner@a.test", branchA.Id, ct);
            await AddPatientAsync(sp, db, TenantA, "Petrosyan", "Anna", ct);
            await db.SaveChangesAsync(ct);
            await AddAppointmentAsync(sp, db, TenantA, ct);
        }

        using (tenantContext.UseTenant(TenantB))
        {
            // Same key in another clinic is a different record (unique per tenant).
            db.IdempotencyRecords.Add(new IdempotencyRecord(TenantB, "key-1", new string('b', 64), DateTimeOffset.UtcNow, TimeSpan.FromHours(24)));
            var branchB = await db.Branches.SingleAsync(ct);
            db.ClosureDays.Add(new ClosureDay(TenantB, branchB.Id, new DateOnly(2026, 12, 31), "Clinic B closed"));
            var roomB = new Room(TenantB, branchB.Id, "Room B", RoomKind.Surgery, 0);
            db.Rooms.Add(roomB);
            db.DentalChairs.Add(new DentalChair(TenantB, branchB.Id, roomB.Id, "Chair B", 0));
            await AddOwnerProfileAsync(db, TenantB, "owner@b.test", branchB.Id, ct);
            await AddPatientAsync(sp, db, TenantB, "Petrosyan", "Bella", ct);
            await db.SaveChangesAsync(ct);
            await AddAppointmentAsync(sp, db, TenantB, ct);
        }
    }

    /// <summary>A new DI scope with the tenant context set to the given tenant (or none).</summary>
    internal AsyncServiceScope CreateScope(Guid? tenantId, out AppDbContext db)
    {
        var scope = Factory.Services.CreateAsyncScope();
        if (tenantId is { } id)
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetRequestContext(id, Guid.CreateVersion7(), new HashSet<string>());
        }

        db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return scope;
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
    }

    private static async Task AddOwnerProfileAsync(AppDbContext db, Guid tenantId, string email, Guid branchId, CancellationToken ct)
    {
        var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync(ct);
        var membership = await db.Memberships.SingleAsync(m => m.UserId == userId, ct);
        var employee = new Employee(tenantId, membership.Id);
        employee.Update("+374 10 000000", "Owner", [branchId], [], null);
        db.Employees.Add(employee);

        // Schedule rows exist in both clinics so the generic isolation tests cover them.
        db.DoctorShifts.Add(new DoctorShift(tenantId, membership.Id, branchId, DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(13, 0)));
        // One priced service per clinic, provided by the doctor who works in both clinics.
        var category = await db.ServiceCategories.FirstAsync(c => c.Code == "Therapy", ct);
        var service = new DentalService(tenantId, new ServiceDetails(category.Id, "Filling", null, 60, null, null));
        var doctorUserId = await db.Users.Where(u => u.Email == "doctor@ab.test").Select(u => u.Id).SingleAsync(ct);
        var doctor = await db.Memberships.SingleAsync(m => m.UserId == doctorUserId, ct);
        service.SetDoctors([(doctor.Id, null)]);
        db.Services.Add(service);
        db.ServicePrices.Add(new ServicePrice(tenantId, service.Id, null, 20000m, DateTimeOffset.UtcNow.AddDays(-10), DateTimeOffset.UtcNow));

        db.DoctorScheduleExceptions.Add(new DoctorScheduleException(
            tenantId, membership.Id, ScheduleExceptionKind.Training, new DateTimeOffset(2026, 12, 1, 5, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), "Course"));
    }

    /// <summary>A fictional patient per clinic, numbered by the real counter like cards created through the API.</summary>
    private static async Task AddPatientAsync(IServiceProvider sp, AppDbContext db, Guid tenantId, string lastName, string firstName, CancellationToken ct)
    {
        var number = await sp.GetRequiredService<ITenantCounters>().NextAsync(tenantId, TenantCounter.PatientNumber, ct);
        var details = new PatientDetails(firstName, lastName, null, new DateOnly(1990, 5, 1), null, "+374 10 111111", null, null, "hy-AM", null, null);
        var adult = new Patient(tenantId, number, details, new DateOnly(2026, 12, 15), DateTimeOffset.UtcNow);
        db.Patients.Add(adult);

        // A child with the adult as a confirmed representative, a consent and a note: rows for every patient table.
        var childNumber = await sp.GetRequiredService<ITenantCounters>().NextAsync(tenantId, TenantCounter.PatientNumber, ct);
        var child = new Patient(tenantId, childNumber, details with { FirstName = "Child", DateOfBirth = new DateOnly(2018, 3, 1) },
            new DateOnly(2026, 12, 15), DateTimeOffset.UtcNow);
        db.Patients.Add(child);
        var guardian = new PatientGuardian(tenantId, child.Id, new GuardianDetails(adult.Id, null, null, GuardianRelationship.Mother), DateTimeOffset.UtcNow);
        guardian.ConfirmAuthority("Birth certificate", null, DateTimeOffset.UtcNow);
        db.PatientGuardians.Add(guardian);
        db.PatientConsents.Add(new PatientConsent(tenantId, child.Id, ConsentTemplates.PersonalData, ConsentMethod.Paper, guardian.Id, null, DateTimeOffset.UtcNow));
        db.PatientNotes.Add(new PatientNote(tenantId, adult.Id, "Prefers mornings", null, DateTimeOffset.UtcNow));

        // A medical history version (task 4.1): the content is opaque here, only the table matters.
        db.MedicalHistoryRevisions.Add(new MedicalHistoryRevision(tenantId, child.Id, 1,
            sp.GetRequiredService<IPatientDataProtector>().Protect("{}"), null, DateTimeOffset.UtcNow));

        // A clean medical file and a clinic logo (task 4.6); the content is not needed for the table tests.
        var file = new PatientFile(tenantId, child.Id, null, 55, PatientFileCategory.Xray,
            sp.GetRequiredService<IPatientDataProtector>().Protect("{\"fileName\":\"fixture.png\"}"), FileFormats.Png, 10, new string('0', 64), null,
            DateTimeOffset.UtcNow);
        file.SetScanResult(ScanStatus.Clean, null, DateTimeOffset.UtcNow);
        db.PatientFiles.Add(file);
        db.ClinicLogos.Add(new ClinicLogo(tenantId, FileFormats.Png, 10, null, DateTimeOffset.UtcNow));

        // A tooth record (task 4.3).
        db.ToothRecords.Add(new ToothRecord(tenantId, child.Id, 55, 1,
            sp.GetRequiredService<IPatientDataProtector>().Protect("{}"), null, null, null, DateTimeOffset.UtcNow));
    }

    /// <summary>A past visit per clinic (doctor who works in both, the clinic's chair and first patient): rows for the scheduling tables.</summary>
    private static async Task AddAppointmentAsync(IServiceProvider sp, AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var doctorUserId = await db.Users.Where(u => u.Email == "doctor@ab.test").Select(u => u.Id).SingleAsync(ct);
        var doctor = await db.Memberships.SingleAsync(m => m.UserId == doctorUserId, ct);
        var chair = await db.DentalChairs.FirstAsync(ct);
        var patient = await db.Patients.OrderBy(p => p.PatientNumber).FirstAsync(ct);
        var service = await db.Services.FirstAsync(ct);
        var start = new DateTimeOffset(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);
        var appointment = new Appointment(tenantId, new AppointmentSlot(chair.BranchId, doctor.Id, chair.Id, start, start.AddMinutes(60)),
            patient.Id, BookingSource.Phone, "Check-up", null, null, start.AddDays(-7));
        appointment.AddService(service.Id, 60);
        db.Appointments.Add(appointment);
        db.AppointmentStatusHistory.Add(new AppointmentStatusChange(tenantId, appointment.Id, null, appointment.Status, null, null, start.AddDays(-7)));

        // A visit record with a final note per clinic (task 4.2); the content is opaque here, only the tables matter.
        var encounter = new Encounter(tenantId, appointment.Id, patient.Id, doctor.Id, chair.BranchId, start);
        db.Encounters.Add(encounter);
        var note = new ClinicalNote(tenantId, encounter.Id, patient.Id, start);
        db.ClinicalNotes.Add(note);
        db.ClinicalNoteRevisions.Add(note.Finalize(new ClinicalNoteContent("Check-up", null, null, null), "{}", null, start));
        db.Diagnoses.Add(new Diagnosis(tenantId, patient.Id, encounter.Id, 36, "{}", null, start)); // task 4.4
        var procedure = new Procedure(tenantId, patient.Id, encounter.Id, service.Id, doctor.Id, 36, ["occlusal"], null, start);
        db.Procedures.Add(procedure);

        // An approved treatment plan with an item done at that visit, and its history (task 4.5).
        var plan = new TreatmentPlan(tenantId, patient.Id, null, sp.GetRequiredService<IPatientDataProtector>().Protect("{\"title\":\"Fixture plan\"}"), null, start);
        db.TreatmentPlans.Add(plan);
        var item = new TreatmentPlanItem(tenantId, plan, service.Id, 36, ["occlusal"], 20000m, 1);
        db.TreatmentPlanItems.Add(item);
        plan.Propose([item]);
        plan.Approve(null, start);
        item.Complete(procedure.Id, start);
        plan.Refresh([item]);
        db.TreatmentPlanChanges.Add(new TreatmentPlanChange(tenantId, plan.Id, null, TreatmentPlanChange.Created, null, start));

        // A recall item per clinic (task 3.9), so the isolation tests cover the table.
        db.PatientRecalls.Add(new PatientRecall(tenantId, patient.Id, service.Id, appointment.Id, start, 6));

        // An import draft per clinic (task 3.10).
        var batch = new ImportBatch(tenantId, ImportKind.Patients, "old-list.csv", new string('0', 64), "[\"Last name\",\"First name\"]",
            "{\"lastName\":0,\"firstName\":1}", 1, null, start);
        db.ImportBatches.Add(batch);
        db.ImportRows.Add(new ImportRow(tenantId, batch.Id, 2, "[\"Draft\",\"Row\"]"));
        await db.SaveChangesAsync(ct);
    }

    private static async Task LinkAsync(AppDbContext db, string email, string subject, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.Email == email, ct);
        user.LinkIdentity(TestAuthHandler.Issuer, subject);
        await db.SaveChangesAsync(ct);
    }
}
