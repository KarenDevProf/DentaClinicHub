using DentaClinicHub.Application.Clinical;
using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Scheduling;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.AspNetCore.Mvc;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>Calendar visits (task 3.3): create through the booking service, read by range.</summary>
internal static class AppointmentEndpoints
{
    public static void MapAppointmentEndpoints(this RouteGroupBuilder api)
    {
        var appointments = api.MapTenantGroup().WithTags("Appointments");

        appointments.MapGet("/appointments", (DateTimeOffset from, DateTimeOffset to, Guid? branchId, Guid? doctorId, Guid? chairId, Guid? patientId, BookingService s, CancellationToken ct) =>
                s.ListAsync(from, to, branchId, doctorId, chairId, patientId, ct))
            .RequirePermission(Permissions.AppointmentsRead)
            .WithName("ListAppointments");

        appointments.MapGet("/calendar", (Guid branchId, DateOnly from, DateOnly to, CalendarService s, CancellationToken ct) => s.GetAsync(branchId, from, to, ct))
            .RequirePermission(Permissions.AppointmentsRead)
            .WithName("GetCalendar");

        appointments.MapGet("/booking-options", (Guid branchId, BookingService s, CancellationToken ct) => s.GetOptionsAsync(branchId, ct))
            .RequirePermission(Permissions.AppointmentsCreate)
            .WithName("GetBookingOptions");

        // Free start times for the booking form (task 3.7): a suggestion, the booking engine decides at booking time.
        appointments.MapGet("/availability", (
                    Guid branchId,
                    [FromQuery] Guid[]? serviceIds,
                    Guid? doctorId,
                    Guid? chairId,
                    int? durationMinutes,
                    DateOnly? from,
                    int? days,
                    int? step,
                    int? limit,
                    AvailabilityService s,
                    CancellationToken ct) =>
                s.FindAsync(branchId, serviceIds ?? [], doctorId, chairId, durationMinutes, from, days ?? 14, step ?? 15, limit ?? 10, ct))
            .RequirePermission(Permissions.AppointmentsRead)
            .WithName("FindFreeSlots");

        // A repeated series: each visit is booked on its own; dates that do not fit come back in "skipped".
        appointments.MapPost("/appointments/series", (
                    CreateAppointmentSeriesRequest request,
                    [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                    BookingService s,
                    CancellationToken ct) => s.CreateSeriesAsync(request, idempotencyKey, ct))
            .RequirePermission(Permissions.AppointmentsCreate)
            .WithName("CreateAppointmentSeries");

        appointments.MapGet("/appointments/{appointmentId:guid}", (Guid appointmentId, BookingService s, CancellationToken ct) => s.GetAsync(appointmentId, ct))
            .RequirePermission(Permissions.AppointmentsRead)
            .WithName("GetAppointment");

        // 409 with code SLOT_UNAVAILABLE and a reason when the time cannot be booked. A repeated request with the same
        // Idempotency-Key gets the first answer instead of a second visit.
        appointments.MapPost("/appointments", async (
                    Guid tenantId,
                    CreateAppointmentRequest request,
                    [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                    BookingService s,
                    CancellationToken ct) =>
                {
                    var created = await s.CreateAsync(request, idempotencyKey, ct);
                    return TypedResults.Created($"/api/v1/tenants/{tenantId}/appointments/{created.Id}", created);
                })
            .RequirePermission(Permissions.AppointmentsCreate)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CreateAppointment");
        appointments.MapGet("/appointments/{appointmentId:guid}/history", (Guid appointmentId, BookingService s, CancellationToken ct) =>
                s.GetHistoryAsync(appointmentId, ct))
            .RequirePermission(Permissions.AppointmentsRead)
            .WithName("GetAppointmentHistory");

        appointments.MapPost("/appointments/{appointmentId:guid}/reschedule", (Guid appointmentId, RescheduleAppointmentRequest request, BookingService s, CancellationToken ct) =>
                s.RescheduleAsync(appointmentId, request, ct))
            .RequirePermission(Permissions.AppointmentsUpdate)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("RescheduleAppointment");

        appointments.MapPost("/appointments/{appointmentId:guid}/cancel", (Guid appointmentId, CancelAppointmentRequest request, BookingService s, CancellationToken ct) =>
                s.ChangeStatusAsync(appointmentId, AppointmentStatus.Cancelled, request.Reason, ct))
            .RequirePermission(Permissions.AppointmentsCancel)
            .WithName("CancelAppointment");

        // Front desk steps: Appointments.Update. Clinical steps (start, complete) also need MedicalRecords.Create.
        MapStep(appointments, "confirm", AppointmentStatus.Confirmed, "ConfirmAppointment");
        MapStep(appointments, "arrive", AppointmentStatus.Arrived, "MarkAppointmentArrived");
        MapStep(appointments, "no-show", AppointmentStatus.NoShow, "MarkAppointmentNoShow");

        // Clinical steps open and close the doctor's encounter (task 4.2): completing needs a final clinical note.
        appointments.MapPost("/appointments/{appointmentId:guid}/start", (Guid appointmentId, EncounterService s, CancellationToken ct) => s.StartAsync(appointmentId, ct))
            .RequirePermission(Permissions.AppointmentsUpdate)
            .RequirePermission(Permissions.MedicalRecordsCreate)
            .WithName("StartAppointment");
        appointments.MapPost("/appointments/{appointmentId:guid}/complete", (Guid appointmentId, EncounterService s, CancellationToken ct) => s.CompleteAsync(appointmentId, ct))
            .RequirePermission(Permissions.AppointmentsUpdate)
            .RequirePermission(Permissions.MedicalRecordsCreate)
            .WithName("CompleteAppointment");
    }

    private static RouteHandlerBuilder MapStep(RouteGroupBuilder group, string action, AppointmentStatus to, string name) =>
        group.MapPost($"/appointments/{{appointmentId:guid}}/{action}", (Guid appointmentId, BookingService s, CancellationToken ct) =>
                s.ChangeStatusAsync(appointmentId, to, null, ct))
            .RequirePermission(Permissions.AppointmentsUpdate)
            .WithName(name);
}
