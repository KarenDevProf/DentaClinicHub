using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Scheduling;

/// <summary>Task 3.3: the booking service on a real SQL Server (locks, re-checks in the transaction, idempotency).</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed partial class BookingApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly TimeZoneInfo Yerevan = TimeZoneInfo.FindSystemTimeZoneById("Asia/Yerevan");

    private readonly TwoClinicsDatabase _data = new(sql);

    private Guid _branch;
    private Guid _chair1;
    private Guid _chair2;
    private Guid _doctor;
    private Guid _secondDoctor;
    private Guid _patient;
    private Guid _filling;
    private Guid _cleaning;
    private Guid _ownerOnlyService;
    private DateOnly _day;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _data.InitializeAsync();
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var tenant = _data.TenantA;

        var branch = await db.Branches.SingleAsync(Ct);
        _branch = branch.Id;
        var everyDay = Enum.GetValues<DayOfWeek>().Select(d => new OpeningInterval(d, new TimeOnly(8, 0), new TimeOnly(20, 0)));
        branch.Update(new BranchDetails(branch.Name, branch.Address, branch.City, branch.Phone, branch.TimeZoneId), everyDay);
        var chair1 = await db.DentalChairs.SingleAsync(Ct);
        var chair2 = new DentalChair(tenant, branch.Id, chair1.RoomId, "Chair 2", 1);
        db.DentalChairs.Add(chair2);
        (_chair1, _chair2) = (chair1.Id, chair2.Id);

        // Two doctors with the same week: 09:00–18:00 every day in branch A.
        var doctorRole = await db.Roles.SingleAsync(r => r.Code == RoleTemplates.Doctor, Ct);
        _doctor = await MembershipAsync(db, "doctor@ab.test");
        _secondDoctor = await MembershipAsync(db, "admin@a.test");
        var admin = await db.Memberships.Include(m => m.Roles).SingleAsync(m => m.Id == _secondDoctor, Ct);
        admin.AssignRole(doctorRole);
        foreach (var id in new[] { _doctor, _secondDoctor })
        {
            var employee = new Employee(tenant, id);
            employee.Update(null, null, [branch.Id], [], null);
            db.Employees.Add(employee);
            db.DoctorShifts.AddRange(Enum.GetValues<DayOfWeek>().Select(d => new DoctorShift(tenant, id, branch.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))));
        }

        // Services: the seeded "Filling" (60 min, provided by the shared doctor), a cleaning the doctor does in 45 instead
        // of 30 minutes, and a service only the owner provides.
        var filling = await db.Services.Include(s => s.Doctors).SingleAsync(Ct);
        filling.SetDoctors([(_doctor, null), (_secondDoctor, null)]);
        var category = await db.ServiceCategories.FirstAsync(Ct);
        var cleaning = new DentalService(tenant, new ServiceDetails(category.Id, "Cleaning", null, 30, null, null));
        cleaning.SetDoctors([(_doctor, 45)]);
        var ownerOnly = new DentalService(tenant, new ServiceDetails(category.Id, "Implant consult", null, 30, null, null));
        ownerOnly.SetDoctors([(await MembershipAsync(db, "owner@a.test"), null)]);
        db.Services.AddRange(cleaning, ownerOnly);
        (_filling, _cleaning, _ownerOnlyService) = (filling.Id, cleaning.Id, ownerOnly.Id);

        _patient = await db.Patients.Where(p => p.FirstName == "Anna").Select(p => p.Id).SingleAsync(Ct);

        // A future working day that is not a seeded closure day; the next day is closed, the one after has a vacation.
        _day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Yerevan).DateTime).AddDays(3);
        while (await db.ClosureDays.AnyAsync(c => c.Date == _day || c.Date == _day.AddDays(1), Ct))
        {
            _day = _day.AddDays(3);
        }

        db.ClosureDays.Add(new ClosureDay(tenant, branch.Id, _day.AddDays(1), "Inventory"));
        db.DoctorScheduleExceptions.Add(new DoctorScheduleException(tenant, _doctor, ScheduleExceptionKind.Vacation, At(10, 0, 2), At(12, 0, 2), null));
        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private static async Task<Guid> MembershipAsync(DentaClinicHub.Infrastructure.Persistence.AppDbContext db, string email)
    {
        var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync(Ct);
        return await db.Memberships.Where(m => m.UserId == userId).Select(m => m.Id).SingleAsync(Ct);
    }

    /// <summary>Local Yerevan time on the test day (plus days) as UTC.</summary>
    private DateTimeOffset At(int hour, int minute, int plusDays = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(_day.AddDays(plusDays).ToDateTime(new TimeOnly(hour, minute)), Yerevan), TimeSpan.Zero);

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private CreateAppointmentRequest Request(DateTimeOffset start, Guid? doctor = null, Guid? chair = null, IReadOnlyList<Guid>? services = null, int? minutes = null) =>
        new(_branch, _patient, doctor ?? _doctor, chair ?? _chair1, start, services ?? [_filling], minutes, "Phone", "Toothache", null);

    private Task<HttpResponseMessage> PostAsync(HttpClient client, CreateAppointmentRequest request, string? key = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, Url("/appointments")) { Content = JsonContent.Create(request) };
        if (key is not null)
        {
            message.Headers.Add("Idempotency-Key", key);
        }

        return client.SendAsync(message, Ct);
    }

    private static async Task<AppointmentResponse> CreatedAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AppointmentResponse>(Ct))!;
    }

    private static async Task<JsonElement> ProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        var response = await request;
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task AssertSlotUnavailableAsync(Task<HttpResponseMessage> request, string reason)
    {
        var problem = await ProblemAsync(request, HttpStatusCode.Conflict);
        Assert.Equal("SLOT_UNAVAILABLE", problem.GetProperty("code").GetString());
        Assert.Equal(reason, problem.GetProperty("reason").GetString());
    }

    private static async Task AssertInvalidAsync(Task<HttpResponseMessage> request, string field, string code)
    {
        var problem = await ProblemAsync(request, HttpStatusCode.BadRequest);
        Assert.Equal(field, problem.GetProperty("field").GetString());
        Assert.Equal(code, problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Receptionist_books_a_visit_whose_length_comes_from_the_services_and_the_doctor()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var response = await PostAsync(reception, Request(At(10, 0), services: [_cleaning, _filling]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<AppointmentResponse>(Ct))!;

        Assert.Equal(At(10, 0), created.StartAtUtc);
        Assert.Equal(At(11, 45), created.EndAtUtc); // cleaning 45 (this doctor) + filling 60
        Assert.Equal("Scheduled", created.Status);
        Assert.Equal("Phone", created.Source);
        Assert.Equal("Petrosyan Anna", created.PatientName);
        Assert.Equal("Doctor AB", created.DoctorName);
        Assert.Equal(["Cleaning", "Filling"], created.Services.Select(s => s.Name));
        Assert.Equal($"/api/v1/tenants/{_data.TenantA}/appointments/{created.Id}", response.Headers.Location?.OriginalString);

        var list = (await reception.GetFromJsonAsync<AppointmentResponse[]>(
            Url($"/appointments?from={At(0, 0):O}&to={At(0, 0, 1):O}&patientId={_patient}".Replace("+", "%2B", StringComparison.Ordinal)), Ct))!;
        Assert.Equal(created.Id, Assert.Single(list).Id);

        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var history = await db.AppointmentStatusHistory.SingleAsync(h => h.AppointmentId == created.Id, Ct);
        Assert.Null(history.FromStatus);
        Assert.Equal(AppointmentStatus.Scheduled, history.ToStatus);
    }

    [Fact]
    public async Task The_booking_form_offers_the_doctors_of_the_branch_its_chairs_and_services()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var options = (await reception.GetFromJsonAsync<BookingOptionsResponse>(Url($"/booking-options?branchId={_branch}"), Ct))!;

        Assert.Equal(["Admin A", "Doctor AB"], options.Doctors.Select(d => d.Name));
        Assert.Equal(["Chair 1", "Chair 2"], options.Chairs.Select(c => c.Name));
        Assert.Equal([_doctor], options.Services.Single(s => s.ServiceId == _cleaning).DoctorIds);
        Assert.Equal(HttpStatusCode.NotFound, (await reception.GetAsync(Url($"/booking-options?branchId={Guid.CreateVersion7()}"), Ct)).StatusCode);
    }

    [Fact]
    public async Task The_same_doctor_or_chair_cannot_be_booked_twice_but_back_to_back_visits_fit()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        await CreatedAsync(PostAsync(reception, Request(At(10, 0))));

        await AssertSlotUnavailableAsync(PostAsync(reception, Request(At(10, 30), chair: _chair2)), "doctorBusy");
        await AssertSlotUnavailableAsync(PostAsync(reception, Request(At(9, 30), doctor: _secondDoctor)), "chairBusy");
        await CreatedAsync(PostAsync(reception, Request(At(11, 0)))); // [10:00, 11:00) then [11:00, 12:00)
        await CreatedAsync(PostAsync(reception, Request(At(10, 0), doctor: _secondDoctor, chair: _chair2)));
    }

    [Fact]
    public async Task Opening_hours_shifts_closure_days_and_absences_are_checked()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        await AssertSlotUnavailableAsync(PostAsync(reception, Request(At(7, 30))), "outsideOpeningHours");
        await AssertSlotUnavailableAsync(PostAsync(reception, Request(At(19, 30))), "outsideOpeningHours"); // ends 20:30
        await AssertSlotUnavailableAsync(PostAsync(reception, Request(At(17, 30))), "outsideShift"); // shift ends 18:00
        await AssertSlotUnavailableAsync(PostAsync(reception, Request(At(10, 0, 1))), "closedDay");
        await AssertSlotUnavailableAsync(PostAsync(reception, Request(At(11, 0, 2))), "doctorAbsent");
        await CreatedAsync(PostAsync(reception, Request(At(12, 0, 2)))); // the vacation ends at 12:00
        await AssertInvalidAsync(PostAsync(reception, Request(DateTimeOffset.UtcNow.AddDays(-1).Date)), "startAtUtc", "inPast");
    }

    [Fact]
    public async Task Wrong_input_is_a_validation_error_not_a_conflict()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        await AssertInvalidAsync(PostAsync(reception, Request(At(10, 0), services: [_ownerOnlyService])), "serviceIds", "notProvided");
        await AssertInvalidAsync(PostAsync(reception, Request(At(10, 0), services: [_filling, _filling])), "serviceIds", "duplicate");
        await AssertInvalidAsync(PostAsync(reception, Request(At(10, 0), services: [])), "durationMinutes", "required");
        await AssertInvalidAsync(PostAsync(reception, Request(At(10, 0), services: [], minutes: 7)), "durationMinutes", "invalid");
        await AssertInvalidAsync(PostAsync(reception, Request(At(10, 3))), "startAtUtc", "invalid");
        await AssertInvalidAsync(PostAsync(reception, Request(At(10, 0), chair: Guid.CreateVersion7())), "chairId", "invalid");
        await AssertInvalidAsync(PostAsync(reception, Request(At(10, 0)) with { Source = "Marketplace" }), "source", "invalid");

        // A card, chair or doctor of clinic B is unknown here.
        await using var scope = _data.CreateScope(_data.TenantB, out var db);
        var patientB = await db.Patients.Select(p => p.Id).FirstAsync(Ct);
        await AssertInvalidAsync(PostAsync(reception, Request(At(10, 0)) with { PatientId = patientB }), "patientId", "invalid");
        Assert.Equal(HttpStatusCode.NotFound,
            (await _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB).PostAsJsonAsync(Url("/appointments"), Request(At(10, 0)), Ct)).StatusCode);

        // A booked minute-free duration works when given explicitly.
        var custom = await CreatedAsync(PostAsync(reception, Request(At(15, 0), services: [], minutes: 20)));
        Assert.Equal(At(15, 20), custom.EndAtUtc);
    }

    [Fact]
    public async Task A_repeated_request_with_the_same_key_returns_the_first_visit()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var first = await CreatedAsync(PostAsync(reception, Request(At(14, 0)), "booking-1"));
        var again = await CreatedAsync(PostAsync(reception, Request(At(14, 0)), "booking-1"));
        await AssertInvalidAsync(PostAsync(reception, Request(At(15, 0)), "booking-1"), "Idempotency-Key", "idempotencyKeyReused");

        Assert.Equal(first.Id, again.Id);
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        Assert.Equal(1, await db.Appointments.CountAsync(a => a.StartAtUtc == At(14, 0), Ct));
    }

    [Fact]
    public async Task Parallel_bookings_of_overlapping_times_leave_exactly_one_visit()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        // Ten requests, each 60 minutes, starting 10:00, 10:05 … 10:45: every pair overlaps. Half use the other chair,
        // so the doctor lock decides; all must agree on a single winner.
        var requests = Enumerable.Range(0, 10)
            .Select(i => PostAsync(reception, Request(At(10, 5 * i), chair: i % 2 == 0 ? _chair1 : _chair2)))
            .ToList();
        var responses = await Task.WhenAll(requests);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var booked = await db.Appointments.Where(a => a.DoctorId == _doctor && a.StartAtUtc >= At(0, 0)).ToListAsync(Ct);
        Assert.Single(booked);
    }

    [Fact]
    public async Task Parallel_bookings_of_one_chair_by_two_doctors_leave_exactly_one_visit()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(i => PostAsync(reception, Request(At(13, 0), doctor: i % 2 == 0 ? _doctor : _secondDoctor, chair: _chair2))));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }
}
