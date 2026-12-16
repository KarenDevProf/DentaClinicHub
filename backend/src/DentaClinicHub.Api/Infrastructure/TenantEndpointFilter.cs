using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Tenancy;

namespace DentaClinicHub.Api.Infrastructure;

/// <summary>
/// Guards every route under /api/v1/tenants/{tenantId}: the caller must be a known user with an active membership
/// in that tenant. Otherwise 404, so that the existence of other clinics is not disclosed (spec section 19).
/// On success the tenant context is set and the tenant query filters apply.
/// </summary>
internal sealed class TenantEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var services = http.RequestServices;
        var ct = http.RequestAborted;

        if (http.GetRouteValue("tenantId") is not string raw || !Guid.TryParse(raw, out var tenantId))
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found");
        }

        var userId = await services.GetRequiredService<CurrentUser>().GetUserIdAsync(ct).ConfigureAwait(false);
        if (userId is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "User is not registered in DentaClinicHub");
        }

        var access = await services.GetRequiredService<TenantAccessService>().ResolveAsync(userId.Value, tenantId, ct).ConfigureAwait(false);
        if (access is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found");
        }

        services.GetRequiredService<ITenantContext>().SetRequestContext(access.TenantId, access.UserId, access.Permissions);
        return await next(context).ConfigureAwait(false);
    }
}

/// <summary>Requires a permission inside the current tenant. Use only on routes under the tenant group.</summary>
internal sealed class PermissionEndpointFilter(string permission) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var tenant = context.HttpContext.RequestServices.GetRequiredService<ITenantContext>();
        if (tenant.TenantId is null)
        {
            throw new InvalidOperationException("PermissionEndpointFilter used outside the tenant route group.");
        }

        if (!tenant.HasPermission(permission))
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Permission required", detail: permission);
        }

        return await next(context).ConfigureAwait(false);
    }
}

internal static class EndpointFilterExtensions
{
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(new PermissionEndpointFilter(permission));
        return builder;
    }
}
