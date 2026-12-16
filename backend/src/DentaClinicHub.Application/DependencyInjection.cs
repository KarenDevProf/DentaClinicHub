using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Identity;
using DentaClinicHub.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.Application;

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
        services.AddScoped<Clinics.ClinicService>();
        services.AddScoped<Clinics.RoomService>();
        services.AddScoped<Clinics.SetupStatusService>();
        services.AddScoped<Staff.StaffService>();
        services.AddScoped<Staff.DoctorScheduleService>();
        services.AddScoped<Catalog.CatalogService>();
        services.AddScoped<Patients.PatientService>();
        services.AddScoped<Patients.PatientRelationsService>();
        services.AddScoped<Clinical.MedicalHistoryService>();
        services.AddScoped<Clinical.DentalChartService>();
        services.AddScoped<Clinical.TreatmentService>();
        services.AddScoped<Clinical.TreatmentPlanService>();
        services.AddScoped<Files.PatientFileService>();
        services.AddScoped<Files.ClinicLogoService>();
        services.AddScoped<Platform.IOutboxHandler, Files.FileScanHandler>();
        services.AddScoped<Clinical.EncounterService>();
        services.AddScoped<Patients.RecallService>();
        services.AddScoped<DataImport.ImportService>();
        services.AddScoped<Platform.IOutboxHandler, Patients.RecallOnVisitCompleted>();
        services.AddScoped<Scheduling.BookingService>();
        services.AddScoped<Scheduling.CalendarService>();
        services.AddScoped<Scheduling.AvailabilityService>();
        services.AddScoped<InvitationService>();
        services.AddScoped<IdentityLinkService>();
        return services;
    }
}
