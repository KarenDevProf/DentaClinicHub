using Hangfire.Dashboard;

namespace DentaClinicHub.Worker.Security;

/// <summary>
/// Platform super administrator: the Keycloak realm role "superadmin" (ADR 0018). It is a platform role, not a clinic
/// role, and gives no access to clinic data in the API. Today it only opens the Hangfire dashboard.
/// </summary>
internal static class SuperAdmin
{
    public const string Policy = "SuperAdmin";
    public const string Role = "superadmin";

    /// <summary>The realm role mapper puts realm roles into this ID token claim.</summary>
    public const string RoleClaim = "roles";
}

/// <summary>
/// Hangfire checks this on every dashboard request (pages and its own AJAX calls), in addition to the endpoint policy.
/// Replaces Hangfire's default "local requests only" filter.
/// </summary>
internal sealed class SuperAdminDashboardFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var user = context.GetHttpContext().User;
        return user.Identity?.IsAuthenticated == true && user.IsInRole(SuperAdmin.Role);
    }
}
