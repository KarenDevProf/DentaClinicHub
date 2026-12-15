using DentClinicHub.Api.Infrastructure;
using DentClinicHub.Application.Scheduling;
using DentClinicHub.Contracts.Scheduling;
using DentClinicHub.Domain.Tenancy;
using Microsoft.AspNetCore.Mvc;

namespace DentClinicHub.Api.Endpoints;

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

        appointments.MapGet("/booking-options", (Guid branchId, BookingService s, CancellationToken ct) => s.GetOptionsAsync(branchId, ct))
            .RequirePermission(Permissions.AppointmentsCreate)
            .WithName("GetBookingOptions");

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
    }
}
