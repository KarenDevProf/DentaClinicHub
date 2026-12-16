using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using DentaClinicHub.Application.Scheduling;
using DentaClinicHub.Contracts.DataImport;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.DataImport;

/// <summary>Task 3.11: import of future appointments through the Booking Engine.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class AppointmentImportApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly TimeZoneInfo Yerevan = TimeZoneInfo.FindSystemTimeZoneById("Asia/Yerevan");

    private readonly TwoClinicsDatabase _data = new(sql);
    private Guid _branch;
    private Guid _chair1;
    private Guid _doctor;
    private Guid _anna;
    private DateOnly _day;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _data.InitializeAsync();
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var tenant = _data.TenantA;
        var branch = await db.Branches.SingleAsync(Ct);
        _branch = branch.Id;
        branch.Update(
            new BranchDetails(branch.Name, branch.Address, branch.City, branch.Phone, branch.TimeZoneId),
            Enum.GetValues<DayOfWeek>().Select(d => new OpeningInterval(d, new TimeOnly(8, 0), new TimeOnly(20, 0))));
        var chair1 = await db.DentalChairs.SingleAsync(Ct);
        _chair1 = chair1.Id;
        db.DentalChairs.Add(new DentalChair(tenant, branch.Id, chair1.RoomId, "Chair 2", 1));

        var userId = await db.Users.Where(u => u.Email == "doctor@ab.test").Select(u => u.Id).SingleAsync(Ct);
        _doctor = await db.Memberships.Where(m => m.UserId == userId).Select(m => m.Id).SingleAsync(Ct);
        var employee = new Employee(tenant, _doctor);
        employee.Update(null, null, [branch.Id], [], null);
        db.Employees.Add(employee);
        db.DoctorShifts.AddRange(Enum.GetValues<DayOfWeek>().Select(d => new DoctorShift(tenant, _doctor, branch.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))));
        _anna = await db.Patients.Where(p => p.FirstName == "Anna").Select(p => p.Id).SingleAsync(Ct);

        _day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Yerevan).DateTime).AddDays(3);
        while (await db.ClosureDays.AnyAsync(c => c.Date == _day || c.Date == _day.AddDays(1), Ct))
        {
            _day = _day.AddDays(3);
        }

        db.ClosureDays.Add(new ClosureDay(tenant, branch.Id, _day.AddDays(1), "Inventory"));
        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private DateTimeOffset At(int hour, int minute = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(_day.ToDateTime(new TimeOnly(hour, minute)), Yerevan), TimeSpan.Zero);

    private string File()
    {
        var d = _day.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var closed = _day.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var past = DateTime.UtcNow.AddDays(-2).ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
        return $"""
            Дата;Время;Врач;Кресло;Номер карты;Телефон;Длительность (мин);Услуга
            {d};10:00;Doctor AB;Chair 1;1;;30;
            {d};10:00;doctor@ab.test;Chair 2;;+374 10 111111;30;
            {d};10:15;Doctor AB;Chair 2;2;;30;
            {closed};11:00;Doctor AB;Chair 1;1;;30;
            {d};12:00;Nobody;Chair 1;1;;30;
            {d};13:00;Doctor AB;Chair 1;99;;30;
            {d};14:00;Doctor AB;Chair 1;№1;;;Filling
            {past};10:00;Doctor AB;Chair 1;1;;30;
            """;
    }

    [Fact]
    public async Task Rows_are_checked_by_the_booking_engine_and_booked_one_by_one_and_a_second_upload_books_nothing()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var preview = await UploadOkAsync(reception, File());
        Assert.Equal(
            [(2, "ok"), (3, "error"), (4, "error"), (5, "error"), (6, "error"), (7, "error"), (8, "ok"), (9, "error")],
            preview.Rows.Select(r => (r.RowNumber, r.Status)));
        Assert.Equal(new ImportRowIssue("phone", "ambiguous"), Assert.Single(preview.Rows[1].Issues)); // Anna and her child share it
        Assert.Equal(new ImportRowIssue("time", "doctorBusy"), Assert.Single(preview.Rows[2].Issues));
        Assert.Equal(2, preview.Rows[2].DuplicateOfRow);
        Assert.Equal(new ImportRowIssue("time", "closedDay"), Assert.Single(preview.Rows[3].Issues));
        Assert.Equal(new ImportRowIssue("doctor", "notFound"), Assert.Single(preview.Rows[4].Issues));
        Assert.Equal(new ImportRowIssue("patientNumber", "notFound"), Assert.Single(preview.Rows[5].Issues));
        Assert.Equal(new ImportRowIssue("time", "inPast"), Assert.Single(preview.Rows[7].Issues));
        Assert.Equal(0, await AppointmentsOnDayAsync());

        // Meanwhile someone books 14:00 by hand: at commit that row is refused by the Booking Engine, the other one is booked.
        var manual = await reception.PostAsJsonAsync(
            Url("/appointments"), new CreateAppointmentRequest(_branch, _anna, _doctor, _chair1, At(14), null, 30, "Phone", null, null), Ct);
        Assert.Equal(HttpStatusCode.Created, manual.StatusCode);

        var committed = await PostOkAsync(reception, $"/imports/appointments/{preview.Id}/commit", new CommitImportRequest(null));
        Assert.Equal("Committed", committed.Status);
        Assert.Equal("created", committed.Rows[0].Status);
        Assert.Equal(new ImportRowIssue("time", "doctorBusy"), Assert.Single(committed.Rows[6].Issues));
        Assert.Equal((1, 7), (committed.Summary.Created, committed.Rows.Count(r => r.Status != "created")));
        var booked = await reception.GetFromJsonAsync<AppointmentResponse>(Url($"/appointments/{committed.Rows[0].EntityId}"), Ct);
        Assert.Equal((At(10), At(10, 30), _anna, "Scheduled"), (booked!.StartAtUtc, booked.EndAtUtc, booked.PatientId, booked.Status));
        Assert.Equal(2, await AppointmentsOnDayAsync());

        // A finished import cannot be committed again; the same file again books nothing.
        var twice = await reception.PostAsJsonAsync(Url($"/imports/appointments/{preview.Id}/commit"), new CommitImportRequest(null), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);
        var again = await UploadOkAsync(reception, File());
        Assert.True(again.SameFileImportedBefore);
        Assert.Equal("alreadyImported", again.Rows[0].Status);
        Assert.Equal("duplicate", again.Rows[6].Status); // the hand-made 14:00 booking of the same patient and doctor
        var second = await PostOkAsync(reception, $"/imports/appointments/{again.Id}/commit", new CommitImportRequest(null));
        Assert.Equal(0, second.Summary.Created);
        Assert.Equal(2, await AppointmentsOnDayAsync());
    }

    [Fact]
    public async Task An_interrupted_commit_can_be_repeated_without_booking_twice()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var d = _day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var draft = await UploadOkAsync(owner, $"Date,Time,Doctor,Chair,Card number,Duration (min)\n{d},09:00,Doctor AB,Chair 1,1,30\n");

        // As if the first commit stopped after booking the row: the batch is "Committing" and the booking exists.
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            var batch = await db.ImportBatches.SingleAsync(b => b.Id == draft.Id, Ct);
            batch.StartCommit();
            await db.SaveChangesAsync(Ct);
            await scope.ServiceProvider.GetRequiredService<BookingService>().CreateAsync(
                new CreateAppointmentRequest(_branch, _anna, _doctor, _chair1, At(9), null, 30, null, null, null), $"import:{draft.Id:N}:2", Ct);
        }

        Assert.Equal(1, await AppointmentsOnDayAsync());

        var first = await PostOkAsync(owner, $"/imports/appointments/{draft.Id}/commit", new CommitImportRequest(null));
        Assert.Equal(1, first.Summary.Created);
        Assert.Equal(1, await AppointmentsOnDayAsync());
    }

    private async Task<int> AppointmentsOnDayAsync()
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var (from, to) = (At(0), At(0).AddDays(1));
        return await db.Appointments.CountAsync(a => a.StartAtUtc >= from && a.StartAtUtc < to, Ct);
    }

    private async Task<ImportBatchResponse> UploadOkAsync(HttpClient client, string csv)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "appointments.csv");
        var response = await client.PostAsync(Url("/imports/appointments"), form, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ImportBatchResponse>(Ct))!;
    }

    private async Task<ImportBatchResponse> PostOkAsync<T>(HttpClient client, string path, T body)
    {
        var response = await client.PostAsJsonAsync(Url(path), body, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ImportBatchResponse>(Ct))!;
    }
}
