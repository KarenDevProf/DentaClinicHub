using DentClinicHub.Api.Infrastructure;
using DentClinicHub.Application.Patients;
using DentClinicHub.Contracts.Patients;
using DentClinicHub.Domain.Tenancy;

namespace DentClinicHub.Api.Endpoints;

/// <summary>Patient cards (task 3.1). ՀԾՀ has its own endpoints and permission (v2.1 §2.1).</summary>
internal static class PatientEndpoints
{
    public static void MapPatientEndpoints(this RouteGroupBuilder api)
    {
        var patients = api.MapTenantGroup().WithTags("Patients");

        patients.MapGet("/patients", (string? search, bool? includeArchived, int? page, int? pageSize, PatientService s, CancellationToken ct) =>
                s.SearchAsync(search, includeArchived ?? false, page ?? 1, pageSize ?? 25, ct))
            .RequirePermission(Permissions.PatientsRead)
            .WithName("SearchPatients");

        patients.MapGet("/patients/duplicates", (string? firstName, string? lastName, DateOnly? dateOfBirth, string? phone, Guid? exceptId, PatientService s, CancellationToken ct) =>
                s.FindDuplicatesAsync(firstName, lastName, dateOfBirth, phone, exceptId, ct))
            .RequirePermission(Permissions.PatientsRead)
            .WithName("FindPossibleDuplicatePatients");

        patients.MapPost("/patients", (SavePatientRequest request, PatientService s, CancellationToken ct) => s.CreateAsync(request, ct))
            .RequirePermission(Permissions.PatientsCreate)
            .WithName("CreatePatient");

        patients.MapGet("/patients/{patientId:guid}", (Guid patientId, PatientService s, CancellationToken ct) => s.GetAsync(patientId, ct))
            .RequirePermission(Permissions.PatientsRead)
            .WithName("GetPatient");

        patients.MapPut("/patients/{patientId:guid}", (Guid patientId, SavePatientRequest request, PatientService s, CancellationToken ct) =>
                s.UpdateAsync(patientId, request, ct))
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("UpdatePatient");

        patients.MapPost("/patients/{patientId:guid}/archive", (Guid patientId, PatientService s, CancellationToken ct) => s.SetArchivedAsync(patientId, true, ct))
            .RequirePermission(Permissions.PatientsArchive)
            .WithName("ArchivePatient");

        patients.MapPost("/patients/{patientId:guid}/restore", (Guid patientId, PatientService s, CancellationToken ct) => s.SetArchivedAsync(patientId, false, ct))
            .RequirePermission(Permissions.PatientsArchive)
            .WithName("RestorePatient");

        patients.MapGet("/patients/{patientId:guid}/public-services-number", (Guid patientId, PatientService s, CancellationToken ct) =>
                s.GetPublicServicesNumberAsync(patientId, ct))
            .RequirePermission(Permissions.PatientsReadPublicServicesNumber)
            .WithName("GetPatientPublicServicesNumber");

        patients.MapPut("/patients/{patientId:guid}/public-services-number", (Guid patientId, SetPublicServicesNumberRequest request, PatientService s, CancellationToken ct) =>
                s.SetPublicServicesNumberAsync(patientId, request, ct))
            .RequirePermission(Permissions.PatientsReadPublicServicesNumber)
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("SetPatientPublicServicesNumber");
    }
}
