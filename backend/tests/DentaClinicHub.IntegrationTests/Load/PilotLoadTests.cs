using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Tenancy;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using DentaClinicHub.Infrastructure.Persistence;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Load;

/// <summary>
/// Task 3.12: the pilot target "up to 15 clinics, up to 100 visits a day per clinic, API p95 under 500 ms" (v2.1).
/// Every clinic books a full day of 100 visits at once, two receptionists in parallel (the day is compressed into
/// seconds, so the load is far higher than a real day), then confirms, moves, cancels and marks arrivals; freed times are
/// rebooked by both receptionists at the same moment, so the booking locks are contended. The API runs in-process on a
/// real SQL Server: the numbers cover the API and the database, not the network, the BFF or token checks.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class PilotLoadTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int Clinics = 15;
    private const int VisitsPerClinic = 100;
    private const int Doctors = 5;
    private const int VisitMinutes = 30;
    private const double P95LimitMs = 500;

    private static readonly TimeZoneInfo Yerevan = TimeZoneInfo.FindSystemTimeZoneById("Asia/Yerevan");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _connectionString = sql.DatabaseConnectionString("dch_load_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly ConcurrentBag<Sample> _samples = [];
    private ApiFactory _factory = null!;
    private DateOnly _day;

    private sealed record Sample(string Operation, double Milliseconds, HttpStatusCode Status);

    private sealed record Clinic(Guid TenantId, string Subject, Guid BranchId, Guid[] Doctors, Guid[] Chairs, Guid ServiceId);

    public async ValueTask InitializeAsync()
    {
        _factory = new ApiFactory(_connectionString);
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().MigrateAsync(Ct);

        // A day two weeks ahead, so every visit is in the future whatever the time of the run.
        _day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Yerevan).DateTime).AddDays(14);
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Fifteen_clinics_book_a_full_day_each_with_api_p95_under_500_ms()
    {
        var clinics = new List<Clinic>();
        for (var c = 0; c <= Clinics; c++)
        {
            clinics.Add(await CreateClinicAsync(c));
        }

        // Clinic 0 warms up the server (JIT, connection pool, query plans) and is not measured.
        await RunClinicDayAsync(clinics[0], visits: 20, measure: false);

        var total = Stopwatch.StartNew();
        var results = await Task.WhenAll(clinics.Skip(1).Select(c => RunClinicDayAsync(c, VisitsPerClinic, measure: true)));
        total.Stop();

        var report = Report(total.Elapsed);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Console.WriteLine(report);

        Assert.DoesNotContain(_samples, s => (int)s.Status >= 500);
        foreach (var result in results)
        {
            Assert.Equal(VisitsPerClinic, result.Booked);
            Assert.Equal(result.Races, result.RaceWinners);
            Assert.Equal(result.Races, result.RaceLosers);
        }

        // Every clinic ends the day with 100 active visits and sees only its own.
        foreach (var clinic in clinics.Skip(1))
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().SetRequestContext(clinic.TenantId, Guid.CreateVersion7(), new HashSet<string>());
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var active = await db.Appointments.CountAsync(
                a => a.Status != AppointmentStatus.Cancelled && a.StartAtUtc >= At(0, 0) && a.StartAtUtc < At(23, 59), Ct);
            Assert.Equal(VisitsPerClinic, active);
        }

        // The pilot target is p95 over all API requests; the report shows each operation for the follow-up.
        var p95 = Percentile(_samples.Select(s => s.Milliseconds), 0.95);
        Assert.True(p95 < P95LimitMs, $"p95 {p95:F0} ms is over {P95LimitMs} ms.\n{report}");
    }

    private sealed record DayResult(int Booked, int Races, int RaceWinners, int RaceLosers);

    /// <summary>One clinic's day: two receptionists find or create the patient and book every visit, then the follow-ups.</summary>
    private async Task<DayResult> RunClinicDayAsync(Clinic clinic, int visits, bool measure)
    {
        using var desk1 = _factory.CreateClientAs(clinic.Subject);
        using var desk2 = _factory.CreateClientAs(clinic.Subject);
        var booked = new ConcurrentDictionary<int, Guid>();

        async Task Desk(HttpClient client, int first)
        {
            for (var i = first; i < visits; i += 2)
            {
                var lastName = "Pilot" + Letters(i);
                var search = await SendAsync(client, measure, "search patients", HttpMethod.Get, Url(clinic, $"/patients?search={lastName}&pageSize=20"));
                Assert.Equal(HttpStatusCode.OK, search.StatusCode);

                var created = await SendAsync(client, measure, "create patient", HttpMethod.Post, Url(clinic, "/patients"),
                    new SavePatientRequest("Visitor", lastName, null, new DateOnly(1980, 1, 1).AddDays(i), null,
                        $"+374 77 {(i * 7919 % 1_000_000).ToString("D6", CultureInfo.InvariantCulture)}", null, null, "hy-AM", null, null));
                Assert.True(created.IsSuccessStatusCode, $"create patient: {created.StatusCode}");
                var patient = (await created.Content.ReadFromJsonAsync<PatientResponse>(Ct))!;

                var doctor = i % Doctors;
                var slot = i / Doctors;
                var free = await SendAsync(client, measure, "free slots", HttpMethod.Get, Url(clinic,
                    $"/availability?branchId={clinic.BranchId}&doctorId={clinic.Doctors[doctor]}&durationMinutes={VisitMinutes}&from={_day:yyyy-MM-dd}&days=1&limit=5"));
                Assert.Equal(HttpStatusCode.OK, free.StatusCode);

                var response = await BookAsync(client, measure, clinic, patient.Id, doctor, clinic.Chairs[doctor], slot);
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
                booked[i] = (await response.Content.ReadFromJsonAsync<AppointmentResponse>(Ct))!.Id;

                if (i % 10 == 0)
                {
                    var day = await SendAsync(client, measure, "calendar day", HttpMethod.Get, Url(clinic, $"/calendar?branchId={clinic.BranchId}&from={_day:yyyy-MM-dd}&to={_day:yyyy-MM-dd}"));
                    Assert.Equal(HttpStatusCode.OK, day.StatusCode);
                }
            }
        }

        await Task.WhenAll(Desk(desk1, 0), Desk(desk2, 1));

        // Follow-ups: confirm every third visit, move every tenth to the spare chair, mark arrivals, cancel every
        // twentieth and let both desks rebook its time at once: exactly one of them gets it.
        var races = 0;
        var winners = 0;
        var losers = 0;
        for (var i = 0; i < visits; i++)
        {
            var id = booked[i];
            if (i % 3 == 0)
            {
                Assert.Equal(HttpStatusCode.OK, (await SendAsync(desk1, measure, "status step", HttpMethod.Post, Url(clinic, $"/appointments/{id}/confirm"))).StatusCode);
            }

            if (i % 10 == 5)
            {
                var move = new RescheduleAppointmentRequest(At(9, 0).AddMinutes(i / Doctors * VisitMinutes), null, clinic.Chairs[Doctors], null);
                Assert.Equal(HttpStatusCode.OK, (await SendAsync(desk2, measure, "reschedule", HttpMethod.Post, Url(clinic, $"/appointments/{id}/reschedule"), move)).StatusCode);
            }

            if (i % 20 == 7)
            {
                Assert.Equal(HttpStatusCode.OK, (await SendAsync(desk1, measure, "cancel", HttpMethod.Post, Url(clinic, $"/appointments/{id}/cancel"),
                    new CancelAppointmentRequest("Patient called"))).StatusCode);
                var patient = await PatientOfAsync(desk1, clinic, id);
                var attempts = await Task.WhenAll(
                    BookAsync(desk1, measure, clinic, patient, i % Doctors, clinic.Chairs[i % Doctors], i / Doctors),
                    BookAsync(desk2, measure, clinic, patient, i % Doctors, clinic.Chairs[i % Doctors], i / Doctors));
                races++;
                winners += attempts.Count(r => r.StatusCode == HttpStatusCode.Created);
                losers += attempts.Count(r => r.StatusCode == HttpStatusCode.Conflict);
            }
            else if (i % 4 == 1)
            {
                Assert.Equal(HttpStatusCode.OK, (await SendAsync(desk2, measure, "status step", HttpMethod.Post, Url(clinic, $"/appointments/{id}/arrive"))).StatusCode);
            }
        }

        return new DayResult(booked.Count, races, winners, losers);
    }

    private static async Task<Guid> PatientOfAsync(HttpClient client, Clinic clinic, Guid appointmentId)
    {
        var response = await client.GetFromJsonAsync<AppointmentResponse>(Url(clinic, $"/appointments/{appointmentId}"), Ct);
        return response!.PatientId!.Value;
    }

    private Task<HttpResponseMessage> BookAsync(HttpClient client, bool measure, Clinic clinic, Guid patientId, int doctor, Guid chair, int slot) =>
        SendAsync(client, measure, "book", HttpMethod.Post, Url(clinic, "/appointments"),
            new CreateAppointmentRequest(clinic.BranchId, patientId, clinic.Doctors[doctor], chair, At(9, 0).AddMinutes(slot * VisitMinutes),
                [clinic.ServiceId], null, "Phone", null, null),
            idempotencyKey: Guid.NewGuid().ToString("N"));

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, bool measure, string operation, HttpMethod method, Uri url, object? body = null, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        var watch = Stopwatch.StartNew();
        var response = await client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        watch.Stop();
        if (measure)
        {
            _samples.Add(new Sample(operation, watch.Elapsed.TotalMilliseconds, response.StatusCode));
        }

        return response;
    }

    /// <summary>A fictional clinic: one branch open 08:00–20:00 every day, five doctors (09:00–19:00), six chairs, a 30-minute service.</summary>
    private async Task<Clinic> CreateClinicAsync(int number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var provisioning = sp.GetRequiredService<TenantProvisioningService>();
        var db = sp.GetRequiredService<AppDbContext>();
        var tenant = await provisioning.CreateTenantAsync($"Load Clinic {number}", $"owner@load{number}.test", $"Owner {number}", true, Ct);
        var receptionist = await provisioning.AddMemberAsync(tenant, $"reception@load{number}.test", $"Reception {number}", [RoleTemplates.Receptionist], Ct);
        var doctorUsers = new List<Guid>();
        for (var d = 0; d < Doctors; d++)
        {
            doctorUsers.Add(await provisioning.AddMemberAsync(tenant, $"doctor{d}@load{number}.test", $"Doctor {number}.{d}", [RoleTemplates.Doctor], Ct));
        }

        var subject = $"reception-load-{number}";
        var user = await db.Users.SingleAsync(u => u.Id == receptionist, Ct);
        user.LinkIdentity(TestAuthHandler.Issuer, subject);

        using (sp.GetRequiredService<ITenantContext>().UseTenant(tenant))
        {
            var branch = await db.Branches.SingleAsync(Ct);
            var everyDay = Enum.GetValues<DayOfWeek>().Select(d => new OpeningInterval(d, new TimeOnly(8, 0), new TimeOnly(20, 0)));
            branch.Update(new BranchDetails(branch.Name, null, null, null, "Asia/Yerevan"), everyDay);
            var room = new Room(tenant, branch.Id, "Room 1", RoomKind.Treatment, 0);
            db.Rooms.Add(room);
            var chairs = Enumerable.Range(0, Doctors + 1).Select(i => new DentalChair(tenant, branch.Id, room.Id, $"Chair {i + 1}", i)).ToList();
            db.DentalChairs.AddRange(chairs);

            var doctors = await db.Memberships.Where(m => doctorUsers.Contains(m.UserId)).Select(m => m.Id).ToArrayAsync(Ct);
            foreach (var doctor in doctors)
            {
                var employee = new Employee(tenant, doctor);
                employee.Update(null, null, [branch.Id], [], null);
                db.Employees.Add(employee);
                db.DoctorShifts.AddRange(Enum.GetValues<DayOfWeek>().Select(d => new DoctorShift(tenant, doctor, branch.Id, d, new TimeOnly(9, 0), new TimeOnly(19, 0))));
            }

            var category = await db.ServiceCategories.FirstAsync(c => c.Code == "Therapy", Ct);
            var service = new DentalService(tenant, new ServiceDetails(category.Id, "Consultation", null, VisitMinutes, null, null));
            service.SetDoctors([.. doctors.Select(d => (d, (int?)null))]);
            db.Services.Add(service);
            await db.SaveChangesAsync(Ct);
            return new Clinic(tenant, subject, branch.Id, doctors, [.. chairs.Select(c => c.Id)], service.Id);
        }
    }

    private DateTimeOffset At(int hour, int minute) =>
        new(TimeZoneInfo.ConvertTimeToUtc(_day.ToDateTime(new TimeOnly(hour, minute)), Yerevan), TimeSpan.Zero);

    private static Uri Url(Clinic clinic, string path) => new($"/api/v1/tenants/{clinic.TenantId}{path}", UriKind.Relative);

    /// <summary>Digits as letters, so names stay valid: 12 → "BC".</summary>
    private static string Letters(int i) => new([.. i.ToString(CultureInfo.InvariantCulture).Select(c => (char)('A' + (c - '0')))]);

    private static double Percentile(IEnumerable<double> values, double share)
    {
        var sorted = values.Order().ToArray();
        var rank = (int)Math.Ceiling(share * sorted.Length) - 1;
        return sorted[Math.Clamp(rank, 0, sorted.Length - 1)];
    }

    private string Report(TimeSpan elapsed)
    {
        var all = _samples.ToArray();
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Load run: {Clinics} clinics x {VisitsPerClinic} visits, {all.Length} requests in {elapsed.TotalSeconds:F1} s ({all.Length / elapsed.TotalSeconds:F0} req/s)");
        text.AppendLine("| operation | requests | p50 ms | p95 ms | p99 ms | max ms | 409 |");
        foreach (var group in all.GroupBy(s => s.Operation).OrderBy(g => g.Key, StringComparer.Ordinal).Append(all.GroupBy(_ => "all").Single()))
        {
            var ms = group.Select(s => s.Milliseconds).ToArray();
            text.AppendLine(CultureInfo.InvariantCulture,
                $"| {group.Key} | {ms.Length} | {Percentile(ms, 0.5):F0} | {Percentile(ms, 0.95):F0} | {Percentile(ms, 0.99):F0} | {ms.Max():F0} | {group.Count(s => s.Status == HttpStatusCode.Conflict)} |");
        }

        return text.ToString();
    }
}
