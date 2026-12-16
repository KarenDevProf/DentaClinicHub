using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Tenancy;
using DentaClinicHub.Contracts.Tenancy;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Api.Endpoints;

internal static class TenancyEndpoints
{
    /// <summary>
    /// Every private clinic endpoint lives under this group: authenticated, tenant membership checked by
    /// <see cref="TenantEndpointFilter"/> (foreign clinic = 404). Add RequirePermission to each endpoint.
    /// </summary>
    public static RouteGroupBuilder MapTenantGroup(this RouteGroupBuilder api) =>
        api.MapGroup("/tenants/{tenantId:guid}")
            .RequireAuthorization()
            .AddEndpointFilter<TenantEndpointFilter>();

    public static void MapTenancyEndpoints(this RouteGroupBuilder api)
    {
        // Not tenant-scoped: the clinics the caller belongs to (clinic selector).
        api.MapGet("/me/tenants", async (CurrentUser currentUser, TenancyQueries queries, CancellationToken ct) =>
            {
                var userId = await currentUser.GetUserIdAsync(ct);
                return userId is null
                    ? Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "User is not registered in DentaClinicHub")
                    : Results.Ok(await queries.GetMyTenantsAsync(userId.Value, ct));
            })
            .RequireAuthorization()
            .Produces<IReadOnlyList<MyTenantResponse>>()
            .WithName("GetMyTenants");

        api.MapGet("/me/invitations", async (CurrentUser currentUser, InvitationService invitations, CancellationToken ct) =>
            {
                var userId = await currentUser.GetUserIdAsync(ct);
                return userId is null
                    ? Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "User is not registered in DentaClinicHub")
                    : Results.Ok(await invitations.GetMyInvitationsAsync(userId.Value, ct));
            })
            .RequireAuthorization()
            .Produces<IReadOnlyList<PendingInvitationResponse>>()
            .WithName("GetMyInvitations");

        api.MapPost("/me/invitations/{tenantId:guid}/accept", async (Guid tenantId, CurrentUser currentUser, InvitationService invitations, CancellationToken ct) =>
            {
                var userId = await currentUser.GetUserIdAsync(ct);
                if (userId is null)
                {
                    return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "User is not registered in DentaClinicHub");
                }

                await invitations.AcceptAsync(userId.Value, tenantId, ct);
                return Results.NoContent();
            })
            .RequireAuthorization()
            .WithName("AcceptInvitation");

        var tenant = api.MapTenantGroup().WithTags("Tenancy");

        tenant.MapGet("/", (TenancyQueries q, CancellationToken ct) => q.GetCurrentTenantAsync(ct))
            .WithName("GetTenant");

        tenant.MapGet("/members", (TenancyQueries q, CancellationToken ct) => q.GetMembersAsync(ct))
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetTenantMembers");

        tenant.MapPost("/members/invitations", async (InviteMemberRequest request, InvitationService invitations, CancellationToken ct) =>
                Results.Ok(await invitations.InviteAsync(request, ct)))
            .RequirePermission(Permissions.EmployeesManage)
            .Produces<InvitationResponse>()
            .WithName("InviteMember");

        tenant.MapGet("/roles", (TenancyQueries q, CancellationToken ct) => q.GetRolesAsync(ct))
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetTenantRoles");

        tenant.MapGet("/audit-log", (TenancyQueries q, CancellationToken ct, int take = 50) => q.GetAuditLogAsync(take, ct))
            .RequirePermission(Permissions.AuditRead)
            .WithName("GetTenantAuditLog");
    }
}
