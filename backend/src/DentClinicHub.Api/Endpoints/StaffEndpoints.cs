using DentClinicHub.Api.Infrastructure;
using DentClinicHub.Application.Staff;
using DentClinicHub.Contracts.Staff;
using DentClinicHub.Domain.Staff;
using DentClinicHub.Domain.Tenancy;

namespace DentClinicHub.Api.Endpoints;

/// <summary>Clinic members after the invitation (task 2.3). Read: Employees.Read; change: Employees.Manage.</summary>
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

        staff.MapGet("/specializations", () => Specialization.All)
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetSpecializations");
    }
}
