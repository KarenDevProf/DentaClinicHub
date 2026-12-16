using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.DataImport;
using DentaClinicHub.Contracts.DataImport;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>
/// Import of patients and of the price list from Excel/CSV (task 3.10, ADR 0020). Same routes for both kinds; patients
/// need Patients.Create, services need Clinics.Manage (as the catalog), future appointments need Appointments.Create. A draft holds patient data, so reading it needs
/// the same permission as committing it.
/// </summary>
internal static class ImportEndpoints
{
    public static void MapImportEndpoints(this RouteGroupBuilder api)
    {
        var imports = api.MapTenantGroup().WithTags("Imports");
        Map(imports, ImportKind.Patients, "patients", "Patient", Permissions.PatientsCreate);
        Map(imports, ImportKind.Services, "services", "Service", Permissions.ClinicsManage);
        Map(imports, ImportKind.Appointments, "appointments", "Appointment", Permissions.AppointmentsCreate);
    }

    private static void Map(RouteGroupBuilder imports, ImportKind kind, string path, string name, string permission)
    {
        imports.MapGet($"/imports/{path}/template", async (string? format, string? language, ImportService s, CancellationToken ct) =>
            {
                var file = await s.TemplateAsync(kind, format, language, ct);
                return Results.File(file.Content, file.ContentType, file.FileName);
            })
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .RequirePermission(permission)
            .WithName($"Download{name}ImportTemplate");

        // The BFF checks the CSRF header for every changing request; the API itself has no cookie session.
        imports.MapPost($"/imports/{path}", async (IFormFile file, ImportService s, CancellationToken ct) =>
            {
                await using var content = file.OpenReadStream();
                return await s.UploadAsync(kind, file.FileName, content, file.Length, ct);
            })
            .DisableAntiforgery()
            .RequirePermission(permission)
            .WithName($"Upload{name}Import");

        imports.MapGet($"/imports/{path}", (ImportService s, CancellationToken ct) => s.ListAsync(kind, ct))
            .RequirePermission(permission)
            .WithName($"List{name}Imports");

        imports.MapGet($"/imports/{path}/{{batchId:guid}}", (Guid batchId, ImportService s, CancellationToken ct) => s.GetAsync(kind, batchId, ct))
            .RequirePermission(permission)
            .WithName($"Get{name}Import");

        imports.MapPut($"/imports/{path}/{{batchId:guid}}/mapping", (Guid batchId, SaveImportMappingRequest request, ImportService s, CancellationToken ct) =>
                s.SaveMappingAsync(kind, batchId, request, ct))
            .RequirePermission(permission)
            .WithName($"Save{name}ImportMapping");

        imports.MapPost($"/imports/{path}/{{batchId:guid}}/commit", (Guid batchId, CommitImportRequest request, ImportService s, CancellationToken ct) =>
                s.CommitAsync(kind, batchId, request, ct))
            .RequirePermission(permission)
            .WithName($"Commit{name}Import");

        imports.MapDelete($"/imports/{path}/{{batchId:guid}}", (Guid batchId, ImportService s, CancellationToken ct) => s.DiscardAsync(kind, batchId, ct))
            .RequirePermission(permission)
            .WithName($"Discard{name}Import");
    }
}
