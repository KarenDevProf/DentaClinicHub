using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Application.Patients;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Clinical;

/// <summary>Task 4.5: treatment plans — statuses, prices and their history, booking an item, doing it at a visit, recall.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class TreatmentPlanApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly TimeZoneInfo Yerevan = TimeZoneInfo.FindSystemTimeZoneById("Asia/Yerevan");

    private readonly TwoClinicsDatabase _data = new(sql);
    private Guid _patient;
    private Guid _service;
    private Guid _branch;
    private Guid _chair;
    private Guid _doctor;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _data.InitializeAsync();

        // The shared doctor works in branch A every day 09:00–18:00 and does the seeded service (price 20 000 AMD).
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var branch = await db.Branches.SingleAsync(Ct);
        var everyDay = Enum.GetValues<DayOfWeek>().Select(d => new OpeningInterval(d, new TimeOnly(8, 0), new TimeOnly(20, 0)));
        branch.Update(new BranchDetails(branch.Name, branch.Address, branch.City, branch.Phone, branch.TimeZoneId), everyDay);
        _branch = branch.Id;
        _chair = await db.DentalChairs.Select(c => c.Id).SingleAsync(Ct);
        var userId = await db.Users.Where(u => u.Email == "doctor@ab.test").Select(u => u.Id).SingleAsync(Ct);
        _doctor = await db.Memberships.Where(m => m.UserId == userId).Select(m => m.Id).SingleAsync(Ct);
        var employee = new Employee(_data.TenantA, _doctor);
        employee.Update(null, null, [branch.Id], [], null);
        db.Employees.Add(employee);
        db.DoctorShifts.AddRange(Enum.GetValues<DayOfWeek>().Select(d => new DoctorShift(_data.TenantA, _doctor, branch.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))));
        var service = await db.Services.Include(s => s.Doctors).SingleAsync(Ct);
        service.SetDoctors([(_doctor, null)]);
        _service = service.Id;
        _patient = await db.Patients.Where(p => p.FirstName == "Anna").Select(p => p.Id).SingleAsync(Ct);
        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private static async Task<TreatmentPlanDto> OkAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TreatmentPlanDto>(Ct))!;
    }

    private static async Task<JsonElement> ProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        var response = await request;
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<string?> FieldAsync(Task<HttpResponseMessage> request) =>
        (await ProblemAsync(request, HttpStatusCode.BadRequest)).GetProperty("field").GetString();

    private async Task<TreatmentPlanDto> ApprovedPlanAsync(HttpClient doctor, int? recallMonths = null)
    {
        var plan = await OkAsync(doctor.PostAsJsonAsync(Url($"/patients/{_patient}/treatment-plans"), new CreateTreatmentPlanRequest("Caries treatment", null), Ct));
        await OkAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/items"),
            new AddTreatmentPlanItemRequest(_service, 36, ["occlusal"], "Composite", _doctor, null, recallMonths), Ct));
        await OkAsync(doctor.PostAsync(Url($"/treatment-plans/{plan.Id}/propose"), null, Ct));
        return await OkAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/approve"), new ApproveTreatmentPlanRequest("Signed on paper"), Ct));
    }

    [Fact]
    public async Task A_plan_takes_prices_from_the_price_list_and_keeps_the_history_of_approval_and_price_changes()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var options = await doctor.GetFromJsonAsync<TreatmentPlanOptionsResponse>(Url("/treatment-plans/options"), Ct);
        Assert.Equal(20000m, Assert.Single(options!.Services).Price);
        Assert.Contains(options.Doctors, d => d.DoctorId == _doctor && d.Name == "Doctor AB");

        var plan = await OkAsync(doctor.PostAsJsonAsync(Url($"/patients/{_patient}/treatment-plans"), new CreateTreatmentPlanRequest("Caries treatment", null), Ct));
        Assert.Equal(("Draft", "Caries treatment"), (plan.Status, plan.Title));
        Assert.Equal("items", await FieldAsync(doctor.PostAsync(Url($"/treatment-plans/{plan.Id}/propose"), null, Ct)));

        await OkAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/items"),
            new AddTreatmentPlanItemRequest(_service, 36, ["distal", "occlusal"], "Composite", _doctor, 2000, null), Ct));
        plan = await OkAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/items"),
            new AddTreatmentPlanItemRequest(_service, 46, null, null, null, null, null), Ct));
        Assert.Equal([(1, 20000m, 2000m, 18000m), (2, 20000m, 0m, 20000m)], plan.Items.Select(i => (i.Sequence, i.Price, i.Discount, i.Total)));
        Assert.Equal(["distal", "occlusal"], plan.Items[0].Surfaces); // the tooth's order (mesial, distal, occlusal…)
        Assert.Equal(("Composite", "Doctor AB", "AMD"), (plan.Items[0].Description, plan.Items[0].DoctorName, plan.Items[0].Currency));
        Assert.Equal(38000m, plan.Total);

        // Before approval a price is a proposal: no reason needed.
        plan = await OkAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/items/{plan.Items[1].Id}/price"),
            new ChangeTreatmentPlanItemPriceRequest(25000, 5000, null), Ct));
        await OkAsync(doctor.PostAsync(Url($"/treatment-plans/{plan.Id}/propose"), null, Ct));
        plan = await OkAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/approve"), new ApproveTreatmentPlanRequest("Signed on paper"), Ct));
        Assert.Equal(("Approved", "Doctor AB"), (plan.Status, plan.ApprovedBy));
        Assert.Equal(["reorder", "cancel"], plan.AllowedActions);

        // After approval: no new items, and a price change needs a reason.
        Assert.Equal("status", await FieldAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/items"),
            new AddTreatmentPlanItemRequest(_service, 11, null, null, null, null, null), Ct)));
        Assert.Equal("reason", await FieldAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/items/{plan.Items[0].Id}/price"),
            new ChangeTreatmentPlanItemPriceRequest(20000, 4000, " "), Ct)));
        plan = await OkAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/items/{plan.Items[0].Id}/price"),
            new ChangeTreatmentPlanItemPriceRequest(20000, 4000, "Loyalty discount"), Ct));
        Assert.Equal(36000m, plan.Total);

        Assert.Equal(["created", "itemAdded", "itemAdded", "itemPriceChanged", "proposed", "approved", "itemPriceChanged"], plan.History.Select(h => h.Action));
        var approval = plan.History.Single(h => h.Action == "approved");
        Assert.Equal((38000m, "Signed on paper", "Doctor AB"), (approval.NewAmount!.Value, approval.Reason, approval.UserName));
        var change = plan.History[^1];
        Assert.Equal((20000m, 2000m, 20000m, 4000m, "Loyalty discount"), (change.OldAmount!.Value, change.OldDiscount!.Value, change.NewAmount!.Value, change.NewDiscount!.Value, change.Reason));
    }

    [Fact]
    public async Task Statuses_and_items_follow_the_rules()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var plan = await OkAsync(doctor.PostAsJsonAsync(Url($"/patients/{_patient}/treatment-plans"), new CreateTreatmentPlanRequest("Plan", null), Ct));
        var items = $"/treatment-plans/{plan.Id}/items";

        Assert.Equal("title", await FieldAsync(doctor.PostAsJsonAsync(Url($"/patients/{_patient}/treatment-plans"), new CreateTreatmentPlanRequest(" ", null), Ct)));
        Assert.Equal("surfaces", await FieldAsync(doctor.PostAsJsonAsync(Url(items), new AddTreatmentPlanItemRequest(_service, 11, ["occlusal"], null, null, null, null), Ct)));
        Assert.Equal("surfaces", await FieldAsync(doctor.PostAsJsonAsync(Url(items), new AddTreatmentPlanItemRequest(_service, null, ["occlusal"], null, null, null, null), Ct)));
        Assert.Equal("discount", await FieldAsync(doctor.PostAsJsonAsync(Url(items), new AddTreatmentPlanItemRequest(_service, null, null, null, null, 30000, null), Ct)));
        Assert.Equal("serviceId", await FieldAsync(doctor.PostAsJsonAsync(Url(items), new AddTreatmentPlanItemRequest(Guid.NewGuid(), null, null, null, null, null, null), Ct)));
        Assert.Equal("recallIntervalMonths", await FieldAsync(doctor.PostAsJsonAsync(Url(items), new AddTreatmentPlanItemRequest(_service, null, null, null, null, null, 61), Ct)));
        Assert.Equal("status", await FieldAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/approve"), new ApproveTreatmentPlanRequest(null), Ct)));

        await OkAsync(doctor.PostAsJsonAsync(Url(items), new AddTreatmentPlanItemRequest(_service, 16, null, null, null, null, null), Ct));
        await OkAsync(doctor.PostAsJsonAsync(Url(items), new AddTreatmentPlanItemRequest(_service, 26, null, null, null, null, null), Ct));
        plan = await OkAsync(doctor.PostAsJsonAsync(Url(items), new AddTreatmentPlanItemRequest(_service, 36, null, null, null, null, null), Ct));

        // Order, back to draft, a cancelled item with its reason.
        Assert.Equal("itemIds", await FieldAsync(doctor.PutAsJsonAsync(Url($"/treatment-plans/{plan.Id}/order"),
            new ReorderTreatmentPlanItemsRequest([plan.Items[0].Id]), Ct)));
        plan = await OkAsync(doctor.PutAsJsonAsync(Url($"/treatment-plans/{plan.Id}/order"),
            new ReorderTreatmentPlanItemsRequest([plan.Items[2].Id, plan.Items[0].Id, plan.Items[1].Id]), Ct));
        Assert.Equal([36, 16, 26], plan.Items.Select(i => i.Tooth!.Value));
        await OkAsync(doctor.PostAsync(Url($"/treatment-plans/{plan.Id}/propose"), null, Ct));
        plan = await OkAsync(doctor.PostAsync(Url($"/treatment-plans/{plan.Id}/return-to-draft"), null, Ct));
        Assert.Equal("Draft", plan.Status);
        Assert.Equal("reason", await FieldAsync(doctor.PostAsJsonAsync(Url($"{items}/{plan.Items[2].Id}/cancel"), new TreatmentPlanReasonRequest(""), Ct)));
        plan = await OkAsync(doctor.PostAsJsonAsync(Url($"{items}/{plan.Items[2].Id}/cancel"), new TreatmentPlanReasonRequest("Not needed"), Ct));
        Assert.Equal(("Cancelled", "Not needed"), (plan.Items[2].Status, plan.Items[2].CancelReason));
        Assert.Empty(plan.Items[2].AllowedActions);
        Assert.Equal(40000m, plan.Total);
        plan = await OkAsync(doctor.PutAsJsonAsync(Url($"{items}/{plan.Items[0].Id}"), new UpdateTreatmentPlanItemRequest("Crown later", _doctor, 6), Ct));
        Assert.Equal(("Crown later", 6), (plan.Items[0].Description, plan.Items[0].RecallIntervalMonths!.Value));

        // A cancelled plan is closed.
        plan = await OkAsync(doctor.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/cancel"), new TreatmentPlanReasonRequest("Patient moved"), Ct));
        Assert.Equal(("Cancelled", "Patient moved"), (plan.Status, plan.CancelReason));
        Assert.Empty(plan.AllowedActions);
        Assert.Equal("status", await FieldAsync(doctor.PutAsJsonAsync(Url($"/treatment-plans/{plan.Id}/title"), new RenameTreatmentPlanRequest("New"), Ct)));
        Assert.Equal("status", await FieldAsync(doctor.PostAsJsonAsync(Url($"{items}/{plan.Items[0].Id}/cancel"), new TreatmentPlanReasonRequest("x"), Ct)));
    }

    [Fact]
    public async Task An_item_is_booked_through_the_booking_engine_done_at_the_visit_and_puts_the_patient_on_recall()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var plan = await ApprovedPlanAsync(doctor, recallMonths: 3);
        var item = plan.Items[0];
        Assert.Equal(["edit", "changePrice", "cancel", "book", "complete"], item.AllowedActions);

        // Booking: same checks as the calendar (outside working hours → 409), the item's service, idempotent retry.
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Yerevan).DateTime).AddDays(3);
        while (await HasClosureAsync(day))
        {
            day = day.AddDays(1);
        }

        DateTimeOffset At(int hour) => new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, 0)), Yerevan), TimeSpan.Zero);
        var book = $"/treatment-plans/{plan.Id}/items/{item.Id}/book";
        await ProblemAsync(doctor.PostAsJsonAsync(Url(book), new BookTreatmentPlanItemRequest(_branch, _doctor, _chair, At(19)), Ct), HttpStatusCode.Conflict);
        var message = new HttpRequestMessage(HttpMethod.Post, Url(book)) { Content = JsonContent.Create(new BookTreatmentPlanItemRequest(_branch, _doctor, _chair, At(10))) };
        message.Headers.Add("Idempotency-Key", "plan-item-1");
        plan = await OkAsync(doctor.SendAsync(message, Ct));
        item = plan.Items[0];
        Assert.Equal(("InProgress", "Scheduled", "Scheduled", At(10)), (plan.Status, item.Status, item.AppointmentStatus, item.AppointmentStartAtUtc!.Value));
        Assert.DoesNotContain("book", item.AllowedActions);
        var again = new HttpRequestMessage(HttpMethod.Post, Url(book)) { Content = JsonContent.Create(new BookTreatmentPlanItemRequest(_branch, _doctor, _chair, At(10))) };
        again.Headers.Add("Idempotency-Key", "plan-item-1");
        Assert.Equal(item.AppointmentId, (await OkAsync(doctor.SendAsync(again, Ct))).Items[0].AppointmentId);
        var visit = await doctor.GetFromJsonAsync<AppointmentResponse>(Url($"/appointments/{item.AppointmentId}"), Ct);
        Assert.Equal((_patient, _service), (visit!.PatientId!.Value, Assert.Single(visit.Services).ServiceId));

        // The visit happens now (moved in the database; the time rules are tested above): the procedure does the item.
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            var appointment = await db.Appointments.SingleAsync(a => a.Id == item.AppointmentId, Ct);
            db.AppointmentStatusHistory.Add(appointment.ChangeStatus(AppointmentStatus.Arrived, null, null, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(Ct);
        }

        var started = await doctor.PostAsync(Url($"/appointments/{item.AppointmentId}/start"), null, Ct);
        var encounter = (await started.Content.ReadFromJsonAsync<AppointmentResponse>(Ct))!.EncounterId!.Value;
        var procedures = $"/encounters/{encounter}/procedures";
        Assert.Equal("treatmentPlanItemId", await FieldAsync(doctor.PostAsJsonAsync(Url(procedures), new AddProcedureRequest(_service, 46, ["occlusal"], null, item.Id), Ct)));
        var done = await doctor.PostAsJsonAsync(Url(procedures), new AddProcedureRequest(_service, 36, ["occlusal"], null, item.Id), Ct);
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        var procedure = Assert.Single((await done.Content.ReadFromJsonAsync<EncounterTreatmentResponse>(Ct))!.Procedures);
        Assert.Equal(item.Id, procedure.TreatmentPlanItemId);

        plan = (await doctor.GetFromJsonAsync<TreatmentPlanListResponse>(Url($"/patients/{_patient}/treatment-plans"), Ct))!.Plans.Single(p => p.Id == plan.Id);
        Assert.Equal(("Completed", "Completed", encounter, 20000m), (plan.Status, plan.Items[0].Status, plan.Items[0].EncounterId!.Value, plan.CompletedTotal));
        Assert.Equal("treatmentPlanItemId", await FieldAsync(doctor.PostAsJsonAsync(Url(procedures), new AddProcedureRequest(_service, 36, null, null, item.Id), Ct)));

        // Voided by mistake: the item is to be done again and the plan is back in progress.
        (await doctor.PostAsJsonAsync(Url($"{procedures}/{procedure.Id}/void"), new WithdrawRequest("Wrong tooth surface"), Ct)).EnsureSuccessStatusCode();
        plan = (await doctor.GetFromJsonAsync<TreatmentPlanListResponse>(Url($"/patients/{_patient}/treatment-plans"), Ct))!.Plans.Single(p => p.Id == plan.Id);
        Assert.Equal(("InProgress", "Scheduled"), (plan.Status, plan.Items[0].Status));
        Assert.Equal(["created", "itemAdded", "proposed", "approved", "itemScheduled", "started", "itemCompleted", "completed", "itemReopened", "reopened"],
            plan.History.Select(h => h.Action));
        (await doctor.PostAsJsonAsync(Url(procedures), new AddProcedureRequest(_service, 36, ["occlusal"], null, item.Id), Ct)).EnsureSuccessStatusCode();

        // The visit is completed: recall in 3 months from the item, not from a service rule.
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            var appointment = await db.Appointments.SingleAsync(a => a.Id == item.AppointmentId, Ct);
            db.AppointmentStatusHistory.Add(appointment.ChangeStatus(AppointmentStatus.Completed, null, null, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(Ct);
            await scope.ServiceProvider.GetRequiredService<RecallService>().RecalculateAsync(null, Ct);
            var recall = await db.PatientRecalls.AsNoTracking().SingleAsync(r => r.PatientId == _patient && r.ServiceId == _service, Ct);
            Assert.Equal((item.AppointmentId!.Value, 3), (recall.LastAppointmentId, recall.IntervalMonths));
        }
    }

    [Fact]
    public async Task Permissions_isolation_and_audit()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var plan = await ApprovedPlanAsync(doctor);
        var list = Url($"/patients/{_patient}/treatment-plans");

        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(list, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/items/{plan.Items[0].Id}/book"),
            new BookTreatmentPlanItemRequest(_branch, _doctor, _chair, DateTimeOffset.UtcNow.AddDays(3)), Ct)).StatusCode);

        // The clinic admin reads plans but neither writes nor approves them.
        using var admin = _data.Factory.CreateClientAs(TwoClinicsDatabase.AdminA);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(list, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(list, new CreateTreatmentPlanRequest("Plan", null), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(Url($"/treatment-plans/{plan.Id}/cancel"), new TreatmentPlanReasonRequest("x"), Ct)).StatusCode);

        // A plan of clinic B is not found from clinic A, even for the doctor who works in both.
        Guid planOfB;
        await using (var scope = _data.CreateScope(_data.TenantB, out var dbB))
        {
            planOfB = await dbB.TreatmentPlans.Select(p => p.Id).SingleAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await doctor.PostAsJsonAsync(Url($"/treatment-plans/{planOfB}/cancel"), new TreatmentPlanReasonRequest("x"), Ct)).StatusCode);

        await using var check = _data.CreateScope(_data.TenantA, out var db);
        var stored = await db.TreatmentPlans.Where(p => p.Id == plan.Id).Select(p => p.ProtectedContent).SingleAsync(Ct);
        Assert.DoesNotContain("Caries", stored, StringComparison.Ordinal);
        var description = await db.TreatmentPlanItems.Where(i => i.PlanId == plan.Id).Select(i => i.ProtectedDescription).SingleAsync(Ct);
        Assert.DoesNotContain("Composite", description!, StringComparison.Ordinal);
        Assert.True(await db.AuditLog.AnyAsync(a => a.EntityType == "TreatmentPlans" && a.Action == "Viewed" && a.EntityId == _patient.ToString(), Ct));
    }

    private async Task<bool> HasClosureAsync(DateOnly day)
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        return await db.ClosureDays.AnyAsync(c => c.Date == day, Ct);
    }
}
