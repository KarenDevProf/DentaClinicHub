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

        // Task 4.2: the doctor's visits and their clinical notes.
        card.MapGet("/encounters", (Guid patientId, EncounterService s, CancellationToken ct) => s.ListForPatientAsync(patientId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetPatientEncounters");

        var encounters = api.MapTenantGroup().WithTags("Clinical").MapGroup("/encounters/{encounterId:guid}");
        encounters.MapGet("", (Guid encounterId, EncounterService s, CancellationToken ct) => s.GetAsync(encounterId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetEncounter");
        encounters.MapPut("/note/draft", (Guid encounterId, SaveClinicalNoteDraftRequest request, EncounterService s, CancellationToken ct) =>
                s.SaveDraftAsync(encounterId, request, ct))
            .RequirePermission(Permissions.MedicalRecordsCreate)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("SaveClinicalNoteDraft");
        encounters.MapPost("/note/finalize", (Guid encounterId, FinalizeClinicalNoteRequest request, EncounterService s, CancellationToken ct) =>
                s.FinalizeAsync(encounterId, request, ct))
            .RequirePermission(Permissions.MedicalRecordsFinalize)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("FinalizeClinicalNote");
        encounters.MapPost("/note/amend", (Guid encounterId, AmendClinicalNoteRequest request, EncounterService s, CancellationToken ct) =>
                s.AmendAsync(encounterId, request, ct))
            .RequirePermission(Permissions.MedicalRecordsFinalize)
            .WithName("AmendClinicalNote");

        card.MapGet("/medical-alerts", (Guid patientId, MedicalHistoryService s, CancellationToken ct) => s.GetAlertsAsync(patientId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetMedicalAlerts");
    }
}
