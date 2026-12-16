using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Staff;
using DentaClinicHub.Contracts.Staff;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>Clinic members after the invitation (task 2.3) and doctor schedules (task 2.4). Read: Employees.Read; change: Employees.Manage.</summary>
internal static class StaffEndpoints
{
    public static void MapStaffEndpoints(this RouteGroupBuilder api)
    {
        var staff = api.MapTenantGroup().WithTags("Staff");

        staff.MapGet("/members/{membershipId:guid}", (Guid membershipId, StaffService s, CancellationToken ct) => s.GetMemberAsync(membershipId, ct))
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetMember");

        staff.MapPut("/members/{membershipId:guid}/roles", (Guid membershipId, SetMemberRolesRequest request, StaffService s, CancellationToken ct) =>
                s.SetRolesAsync(membershipId, request, ct))
            .RequirePermission(Permissions.EmployeesManage)
            .WithName("SetMemberRoles");

        staff.MapPost("/members/{membershipId:guid}/disable", (Guid membershipId, StaffService s, CancellationToken ct) =>
                s.SetAccessAsync(membershipId, enabled: false, ct))
            .RequirePermission(Permissions.EmployeesManage)
            .WithName("DisableMember");

        staff.MapPost("/members/{membershipId:guid}/enable", (Guid membershipId, StaffService s, CancellationToken ct) =>
                s.SetAccessAsync(membershipId, enabled: true, ct))
            .RequirePermission(Permissions.EmployeesManage)
            .WithName("EnableMember");

        staff.MapPut("/members/{membershipId:guid}/profile", (Guid membershipId, SaveEmployeeProfileRequest request, StaffService s, CancellationToken ct) =>
                s.UpdateProfileAsync(membershipId, request, ct))
            .RequirePermission(Permissions.EmployeesManage)
            .WithName("UpdateMemberProfile");

        // Doctor schedule (task 2.4).
        staff.MapGet("/members/{membershipId:guid}/schedule", (Guid membershipId, DoctorScheduleService s, CancellationToken ct) => s.GetScheduleAsync(membershipId, ct))
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetDoctorSchedule");

        staff.MapPut("/members/{membershipId:guid}/schedule", (Guid membershipId, SaveDoctorScheduleRequest request, DoctorScheduleService s, CancellationToken ct) =>
                s.SaveScheduleAsync(membershipId, request, ct))
            .RequirePermission(Permissions.EmployeesManage)
            .WithName("SaveDoctorSchedule");

        staff.MapGet("/members/{membershipId:guid}/schedule-exceptions", (Guid membershipId, DateOnly from, DateOnly to, DoctorScheduleService s, CancellationToken ct) =>
                s.GetExceptionsAsync(membershipId, from, to, ct))
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetScheduleExceptions");

        // The doctor may add their own exceptions (v2.1 §3.3); the service checks Employees.Manage or self.
        staff.MapPost("/members/{membershipId:guid}/schedule-exceptions", (Guid membershipId, CreateScheduleExceptionRequest request, DoctorScheduleService s, CancellationToken ct) =>
                s.CreateExceptionAsync(membershipId, request, ct))
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("CreateScheduleException");

        staff.MapDelete("/members/{membershipId:guid}/schedule-exceptions/{exceptionId:guid}", async (Guid membershipId, Guid exceptionId, DoctorScheduleService s, CancellationToken ct) =>
            {
                await s.DeleteExceptionAsync(membershipId, exceptionId, ct);
                return Results.NoContent();
            })
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("DeleteScheduleException");

        staff.MapGet("/specializations", () => Specialization.All)
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetSpecializations");
    }
}
