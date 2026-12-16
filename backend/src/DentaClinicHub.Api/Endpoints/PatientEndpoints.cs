using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Patients;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>Patient cards (task 3.1) and their representatives, consents, notes, activity (task 3.2). ՀԾՀ has its own permission.</summary>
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

        // Task 3.2: representatives, consents, notes, activity.
        patients.MapGet("/consent-templates", () => PatientRelationsService.GetConsentTemplates())
            .RequirePermission(Permissions.PatientsRead)
            .WithName("GetConsentTemplates");

        var card = patients.MapGroup("/patients/{patientId:guid}");

        card.MapGet("/guardians", (Guid patientId, PatientRelationsService s, CancellationToken ct) => s.GetGuardiansAsync(patientId, ct))
            .RequirePermission(Permissions.PatientsRead)
            .WithName("GetPatientGuardians");

        card.MapPost("/guardians", (Guid patientId, SaveGuardianRequest request, PatientRelationsService s, CancellationToken ct) =>
                s.AddGuardianAsync(patientId, request, ct))
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("AddPatientGuardian");

        card.MapPut("/guardians/{guardianId:guid}", (Guid patientId, Guid guardianId, SaveGuardianRequest request, PatientRelationsService s, CancellationToken ct) =>
                s.UpdateGuardianAsync(patientId, guardianId, request, ct))
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("UpdatePatientGuardian");

        card.MapPost("/guardians/{guardianId:guid}/confirm-authority", (Guid patientId, Guid guardianId, ConfirmGuardianAuthorityRequest request, PatientRelationsService s, CancellationToken ct) =>
                s.ConfirmAuthorityAsync(patientId, guardianId, request, ct))
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("ConfirmPatientGuardianAuthority");

        card.MapDelete("/guardians/{guardianId:guid}", async (Guid patientId, Guid guardianId, PatientRelationsService s, CancellationToken ct) =>
            {
                await s.RemoveGuardianAsync(patientId, guardianId, ct);
                return Results.NoContent();
            })
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("RemovePatientGuardian");

        card.MapGet("/consents", (Guid patientId, PatientRelationsService s, CancellationToken ct) => s.GetConsentsAsync(patientId, ct))
            .RequirePermission(Permissions.PatientsRead)
            .WithName("GetPatientConsents");

        card.MapPost("/consents", (Guid patientId, RecordConsentRequest request, PatientRelationsService s, CancellationToken ct) =>
                s.RecordConsentAsync(patientId, request, ct))
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("RecordPatientConsent");

        card.MapPost("/consents/{consentId:guid}/revoke", (Guid patientId, Guid consentId, PatientRelationsService s, CancellationToken ct) =>
                s.RevokeConsentAsync(patientId, consentId, ct))
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("RevokePatientConsent");

        card.MapGet("/notes", (Guid patientId, PatientRelationsService s, CancellationToken ct) => s.GetNotesAsync(patientId, ct))
            .RequirePermission(Permissions.PatientsRead)
            .WithName("GetPatientNotes");

        card.MapPost("/notes", (Guid patientId, SaveNoteRequest request, PatientRelationsService s, CancellationToken ct) => s.AddNoteAsync(patientId, request, ct))
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("AddPatientNote");

        card.MapPut("/notes/{noteId:guid}", (Guid patientId, Guid noteId, SaveNoteRequest request, PatientRelationsService s, CancellationToken ct) =>
                s.EditNoteAsync(patientId, noteId, request, ct))
            .RequirePermission(Permissions.PatientsUpdate)
            .WithName("EditPatientNote");

        card.MapDelete("/notes/{noteId:guid}", async (Guid patientId, Guid noteId, PatientRelationsService s, CancellationToken ct) =>
            {
                await s.RemoveNoteAsync(patientId, noteId, ct);
                return Results.NoContent();
            })
            .RequirePermission(Permissions.PatientsRead)
            .WithName("RemovePatientNote");

        card.MapGet("/activity", (Guid patientId, PatientRelationsService s, CancellationToken ct) => s.GetActivityAsync(patientId, ct))
            .RequirePermission(Permissions.PatientsRead)
            .WithName("GetPatientActivity");
    }
}
