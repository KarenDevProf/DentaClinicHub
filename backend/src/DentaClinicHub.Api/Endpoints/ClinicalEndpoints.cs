using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Clinical;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Api.Endpoints;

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

        // Task 4.3: the dental chart. Each save is a new version of one tooth; "at" shows the chart as of a moment.
        api.MapTenantGroup().WithTags("Clinical").MapGet("/dental-chart/catalog", () => DentalChartService.Catalog)
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetDentalChartCatalog");
        card.MapGet("/dental-chart", (Guid patientId, DateTimeOffset? at, DentalChartService s, CancellationToken ct) => s.GetAsync(patientId, at, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetDentalChart");
        card.MapGet("/dental-chart/teeth/{tooth:int}/history", (Guid patientId, int tooth, DentalChartService s, CancellationToken ct) =>
                s.GetHistoryAsync(patientId, tooth, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetToothHistory");
        card.MapPut("/dental-chart/teeth/{tooth:int}", (Guid patientId, int tooth, SaveToothRequest request, DentalChartService s, CancellationToken ct) =>
                s.SaveAsync(patientId, tooth, request, ct))
            .RequirePermission(Permissions.MedicalRecordsCreate)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("SaveTooth");

        // Task 4.4: diagnoses and done procedures of a visit, and its effect on the dental chart.
        api.MapTenantGroup().WithTags("Clinical").MapGet("/diagnosis-codes", () => DentalDiagnosisCodes.All)
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetDiagnosisCodes");
        encounters.MapGet("/treatment", (Guid encounterId, TreatmentService s, CancellationToken ct) => s.GetAsync(encounterId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetEncounterTreatment");
        encounters.MapPost("/diagnoses", (Guid encounterId, AddDiagnosisRequest request, TreatmentService s, CancellationToken ct) =>
                s.AddDiagnosisAsync(encounterId, request, ct))
            .RequirePermission(Permissions.MedicalRecordsCreate)
            .WithName("AddDiagnosis");
        encounters.MapPost("/diagnoses/{diagnosisId:guid}/withdraw", (Guid encounterId, Guid diagnosisId, WithdrawRequest request, TreatmentService s,
                CancellationToken ct) => s.WithdrawDiagnosisAsync(encounterId, diagnosisId, request, ct))
            .RequirePermission(Permissions.MedicalRecordsFinalize)
            .WithName("WithdrawDiagnosis");
        encounters.MapPost("/procedures", (Guid encounterId, AddProcedureRequest request, TreatmentService s, CancellationToken ct) =>
                s.AddProcedureAsync(encounterId, request, ct))
            .RequirePermission(Permissions.TreatmentsCreate)
            .WithName("AddProcedure");
        encounters.MapPost("/procedures/{procedureId:guid}/void", (Guid encounterId, Guid procedureId, WithdrawRequest request, TreatmentService s,
                CancellationToken ct) => s.VoidProcedureAsync(encounterId, procedureId, request, ct))
            .RequirePermission(Permissions.TreatmentsUpdate)
            .WithName("VoidProcedure");
        encounters.MapGet("/chart-changes", (Guid encounterId, DentalChartService s, CancellationToken ct) => s.GetEncounterChangesAsync(encounterId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetEncounterChartChanges");

        card.MapGet("/medical-alerts", (Guid patientId, MedicalHistoryService s, CancellationToken ct) => s.GetAlertsAsync(patientId, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetMedicalAlerts");
    }
}
