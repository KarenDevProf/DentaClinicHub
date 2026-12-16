using DentClinicHub.Api.Infrastructure;
using DentClinicHub.Application.Clinical;
using DentClinicHub.Contracts.Clinical;
using DentClinicHub.Domain.Tenancy;

namespace DentClinicHub.Api.Endpoints;

/// <summary>Medical data of a patient (phase 4): only with MedicalRecords.* permissions; every read is audited.</summary>
internal static class ClinicalEndpoints
{
    public static void MapClinicalEndpoints(this RouteGroupBuilder api)
    {
        var card = api.MapTenantGroup().WithTags("Clinical").MapGroup("/patients/{patientId:guid}");

        // Task 4.1: medical history (versions, never overwritten) and the warnings shown before treatment.
        card.MapGet("/medical-history", (Guid patientId, MedicalHistoryService s, CancellationToken ct) => s.GetAsync(patientId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetMedicalHistory");

        card.MapGet("/medical-history/versions", (Guid patientId, MedicalHistoryService s, CancellationToken ct) => s.GetVersionsAsync(patientId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetMedicalHistoryVersions");

        card.MapPut("/medical-history", (Guid patientId, SaveMedicalHistoryRequest request, MedicalHistoryService s, CancellationToken ct) =>
                s.SaveAsync(patientId, request, ct))
            .RequirePermission(Permissions.MedicalRecordsCreate)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("SaveMedicalHistory");

        card.MapGet("/medical-alerts", (Guid patientId, MedicalHistoryService s, CancellationToken ct) => s.GetAlertsAsync(patientId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetMedicalAlerts");
    }
}
