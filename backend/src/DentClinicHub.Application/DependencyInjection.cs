using DentClinicHub.Application.Common;
using DentClinicHub.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace DentClinicHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantAccessService>();
        services.AddScoped<TenantProvisioningService>();
        services.AddScoped<TenancyQueries>();
        return services;
    }
}
