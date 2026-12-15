using DentClinicHub.Api.Infrastructure;
using DentClinicHub.Application.Tenancy;
using DentClinicHub.Contracts.Tenancy;
using DentClinicHub.Domain.Tenancy;

namespace DentClinicHub.Api.Endpoints;

internal static class TenancyEndpoints
{
    public static void MapTenancyEndpoints(this RouteGroupBuilder api)
    {
        // Not tenant-scoped: the clinics the caller belongs to (clinic selector).
        api.MapGet("/me/tenants", async (CurrentUser currentUser, TenancyQueries queries, CancellationToken ct) =>
            {
                var userId = await currentUser.GetUserIdAsync(ct);
                return userId is null
                    ? Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "User is not registered in DentClinicHub")
                    : Results.Ok(await queries.GetMyTenantsAsync(userId.Value, ct));
            })
            .RequireAuthorization()
            .Produces<IReadOnlyList<MyTenantResponse>>()
            .WithName("GetMyTenants");

        var tenant = api.MapGroup("/tenants/{tenantId:guid}")
            .RequireAuthorization()
            .AddEndpointFilter<TenantEndpointFilter>()
            .WithTags("Tenancy");

        tenant.MapGet("/", (TenancyQueries q, CancellationToken ct) => q.GetCurrentTenantAsync(ct))
            .WithName("GetTenant");

        tenant.MapGet("/members", (TenancyQueries q, CancellationToken ct) => q.GetMembersAsync(ct))
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetTenantMembers");

        tenant.MapGet("/roles", (TenancyQueries q, CancellationToken ct) => q.GetRolesAsync(ct))
            .RequirePermission(Permissions.EmployeesRead)
            .WithName("GetTenantRoles");

        tenant.MapGet("/audit-log", (TenancyQueries q, CancellationToken ct, int take = 50) => q.GetAuditLogAsync(take, ct))
            .RequirePermission(Permissions.AuditRead)
            .WithName("GetTenantAuditLog");
    }
}
