using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Patients;
using DentaClinicHub.Application.Tenancy;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Api.Cli;

/// <summary>Two fictional clinics with fictional staff. Synthetic data only (spec section 30).</summary>
internal static class DevSeed
{
    private static readonly (string Email, string Subject)[] DevUsers =
    [
        ("owner.kentron@demo.dentaclinichub.test", "10000000-0000-4000-8000-000000000001"),
        ("doctor.kentron@demo.dentaclinichub.test", "10000000-0000-4000-8000-000000000002"),
        ("reception.kentron@demo.dentaclinichub.test", "10000000-0000-4000-8000-000000000003"),
        ("owner.arabkir@demo.dentaclinichub.test", "10000000-0000-4000-8000-000000000004"),
        ("doctor.arabkir@demo.dentaclinichub.test", "10000000-0000-4000-8000-000000000005"),
    ];

    public static async Task RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<IAppDbContext>();
        if (await db.Users.AnyAsync(u => u.Email == "owner.kentron@demo.dentaclinichub.test", ct))
        {
            await Console.Out.WriteLineAsync("Dev seed already applied.");
            return;
        }

        var provisioning = services.GetRequiredService<TenantProvisioningService>();

        var kentron = await provisioning.CreateTenantAsync("Demo Dental Kentron", "owner.kentron@demo.dentaclinichub.test", "Demo Owner Kentron", true, ct);
        await provisioning.AddMemberAsync(kentron, "doctor.kentron@demo.dentaclinichub.test", "Demo Doctor Kentron", [RoleTemplates.Doctor], ct);
        await provisioning.AddMemberAsync(kentron, "reception.kentron@demo.dentaclinichub.test", "Demo Receptionist Kentron", [RoleTemplates.Receptionist], ct);

        var arabkir = await provisioning.CreateTenantAsync("Demo Dental Arabkir", "owner.arabkir@demo.dentaclinichub.test", "Demo Owner Arabkir", true, ct);
        await provisioning.AddMemberAsync(arabkir, "doctor.arabkir@demo.dentaclinichub.test", "Demo Doctor Arabkir", [RoleTemplates.Doctor], ct);

        // Link to the dev users imported with infrastructure/keycloak/realm-dentaclinichub.json (fixed ids).
        var issuer = services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Keycloak:Issuer"]
            ?? throw new InvalidOperationException("Keycloak:Issuer is not configured.");
        foreach (var (email, subject) in DevUsers)
        {
            var user = await db.Users.SingleAsync(u => u.Email == email, ct);
            user.LinkIdentity(issuer, subject);
        }

        await db.SaveChangesAsync(ct);

        // Kentron gets a filled-in branch (fictional address) and a holiday; Arabkir stays "from scratch" for setup demos.
        using (services.GetRequiredService<ITenantContext>().UseTenant(kentron))
        {
            var branch = await db.Branches.SingleAsync(ct);
            var lunch = new[] { (new TimeOnly(9, 0), new TimeOnly(13, 0)), (new TimeOnly(14, 0), new TimeOnly(19, 0)) };
            branch.Update(
                new BranchDetails("Demo Dental Kentron", "1 Demo Street", "Yerevan", "+374 10 000000", null),
                [
                    .. new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
                        .SelectMany(day => lunch.Select(p => new OpeningInterval(day, p.Item1, p.Item2))),
                    new OpeningInterval(DayOfWeek.Saturday, new TimeOnly(10, 0), new TimeOnly(15, 0)),
                ]);
            db.ClosureDays.Add(new ClosureDay(kentron, null, new DateOnly(2027, 1, 1), "Նոր տարի"));

            var room1 = new Room(kentron, branch.Id, "Կաբինետ 1", RoomKind.Treatment, 0);
            var room2 = new Room(kentron, branch.Id, "Կաբինետ 2", RoomKind.Surgery, 1);
            db.Rooms.AddRange(room1, room2, new Room(kentron, branch.Id, "Ռենտգեն", RoomKind.XRay, 2));
            var chair1 = new DentalChair(kentron, branch.Id, room1.Id, "Բազկաթոռ 1", 0);
            db.DentalChairs.AddRange(
                chair1,
                new DentalChair(kentron, branch.Id, room1.Id, "Բազկաթոռ 2", 1),
                new DentalChair(kentron, branch.Id, room2.Id, "Բազկաթոռ 3", 0));

            // Work profile of the demo doctor (task 2.3).
            var doctorUserId = await db.Users.Where(u => u.Email == "doctor.kentron@demo.dentaclinichub.test").Select(u => u.Id).SingleAsync(ct);
            var doctorMembership = await db.Memberships.SingleAsync(m => m.UserId == doctorUserId, ct);
            var doctor = new Employee(kentron, doctorMembership.Id);
            doctor.Update("+374 10 000001", null, [branch.Id], ["Therapy", "Endodontics"], "#0EA5E9");
            db.Employees.Add(doctor);

            // Weekly shifts (task 2.4): Mon, Wed, Fri 09:00–18:00 in the branch; one external busy block.
            db.DoctorShifts.AddRange(new[] { DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday }
                .Select(day => new DoctorShift(kentron, doctorMembership.Id, branch.Id, day, new TimeOnly(9, 0), new TimeOnly(18, 0))));
            db.DoctorScheduleExceptions.Add(new DoctorScheduleException(
                kentron, doctorMembership.Id, ScheduleExceptionKind.ExternalBusy,
                new DateTimeOffset(2027, 1, 12, 5, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 12, 10, 0, 0, TimeSpan.Zero), null));

            // Services and prices (task 2.5); fictional prices in AMD.
            var categories = await db.ServiceCategories.ToDictionaryAsync(c => c.Code ?? string.Empty, ct);
            var now = DateTimeOffset.UtcNow;
            DentalService? cleaning = null;
            DentalService? consultation = null;
            foreach (var (code, name, minutes, price, byDoctor, recallMonths) in new (string, string, int, decimal, bool, int?)[]
            {
                ("Consultation", "Կոնսուլտացիա", 30, 5000m, true, null),
                ("Therapy", "Լուսային պլոմբ", 60, 20000m, true, null),
                ("Surgery", "Ատամի հեռացում", 30, 15000m, false, null),
                ("HygieneAesthetics", "Պրոֆեսիոնալ մաքրում", 45, 18000m, true, 6),
            })
            {
                var service = new DentalService(kentron, new ServiceDetails(categories[code].Id, name, null, minutes, null, null));
                if (byDoctor)
                {
                    service.SetDoctors([(doctorMembership.Id, null)]);
                }

                // Task 3.9: hygiene is repeated every 6 months, so it has a recall rule.
                service.SetRecall(recallMonths);

                // Task 4.4: a filling and an extraction change the dental chart when done.
                service.SetChartCondition(name switch { "Լուսային պլոմբ" => "filling", "Ատամի հեռացում" => "missing", _ => null });
                cleaning = recallMonths is null ? cleaning : service;
                consultation = code == "Consultation" ? service : consultation;

                db.Services.Add(service);
                db.ServicePrices.Add(new ServicePrice(kentron, service.Id, null, price, now, now));
            }

            // Fictional patients (task 3.1): names in Armenian, so search in Latin and Cyrillic can be tried.
            var counters = services.GetRequiredService<ITenantCounters>();
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var seeded = new List<Patient>();
            foreach (var (first, last, born, phone) in new[]
            {
                ("Աննա", "Դեմոյան", new DateOnly(1988, 4, 12), "+374 77 000101"),
                ("Արամ", "Դեմոյան", new DateOnly(2015, 9, 3), "+374 77 000101"),
                ("Լիլիթ", "Փորձնական", new DateOnly(1979, 1, 25), "+374 91 000202"),
                ("Գևորգ", "Սպասյան", new DateOnly(1992, 6, 18), "+374 93 000303"),
            })
            {
                var number = await counters.NextAsync(kentron, TenantCounter.PatientNumber, ct);
                var patient = new Patient(kentron, number,
                    new PatientDetails(first, last, null, born, null, phone, null, null, "hy-AM", null, PatientSource.WalkIn), today, now);
                seeded.Add(patient);
                db.Patients.Add(patient);
            }

            // Task 3.2: the boy's mother is his representative; she signed the data consent for him and for herself.
            var (mother, son) = (seeded[0], seeded[1]);
            var guardian = new PatientGuardian(kentron, son.Id, new GuardianDetails(mother.Id, null, null, GuardianRelationship.Mother), now);
            guardian.ConfirmAuthority("Ծննդյան վկայական", null, now);
            db.PatientGuardians.Add(guardian);
            db.PatientConsents.Add(new PatientConsent(kentron, son.Id, ConsentTemplates.PersonalData, ConsentMethod.Paper, guardian.Id, null, now));
            db.PatientConsents.Add(new PatientConsent(kentron, mother.Id, ConsentTemplates.PersonalData, ConsentMethod.Paper, null, null, now));
            db.PatientNotes.Add(new PatientNote(kentron, mother.Id, "Նախընտրում է առավոտյան այցեր", null, now));

            // Task 3.9: a completed cleaning about 7 months ago, so the "time to invite" list has an item.
            var visitStart = new DateTimeOffset(now.UtcDateTime.Date.AddDays(-210).AddHours(6), TimeSpan.Zero);
            var visit = new Appointment(kentron, new AppointmentSlot(branch.Id, doctorMembership.Id, chair1.Id, visitStart, visitStart.AddMinutes(45)),
                seeded[2].Id, BookingSource.Phone, null, null, null, visitStart.AddDays(-7));
            visit.AddService(cleaning!.Id, 45);
            db.Appointments.Add(visit);
            foreach (var step in new[] { AppointmentStatus.Arrived, AppointmentStatus.InProgress, AppointmentStatus.Completed })
            {
                db.AppointmentStatusHistory.Add(visit.ChangeStatus(step, null, null, visitStart));
            }

            // Task 3.12: consultations on the three days before the seed that nobody marked, so the receptionist can
            // mark a no-show (possible only after the start time). Each run of the acceptance test uses one.
            for (var daysAgo = 1; daysAgo <= 3; daysAgo++)
            {
                var start = new DateTimeOffset(now.UtcDateTime.Date.AddDays(-daysAgo).AddHours(6), TimeSpan.Zero);
                var missed = new Appointment(kentron, new AppointmentSlot(branch.Id, doctorMembership.Id, chair1.Id, start, start.AddMinutes(30)),
                    seeded[3].Id, BookingSource.Phone, null, null, null, start.AddDays(-7));
                missed.AddService(consultation!.Id, 30);
                db.Appointments.Add(missed);
                db.AppointmentStatusHistory.Add(new AppointmentStatusChange(kentron, missed.Id, null, missed.Status, null, null, start.AddDays(-7)));
            }

            await db.SaveChangesAsync(ct);
            await services.GetRequiredService<RecallService>().RecalculateAsync(null, ct);
        }

        await Console.Out.WriteLineAsync($"Seeded tenants: Kentron {kentron}, Arabkir {arabkir}");
    }
}
