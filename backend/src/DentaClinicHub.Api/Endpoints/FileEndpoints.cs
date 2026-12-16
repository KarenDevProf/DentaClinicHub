using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Files;
using DentaClinicHub.Contracts.Files;
using DentaClinicHub.Domain.Files;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>
/// Medical files and the clinic logo (task 4.6, ADR 0028). Content is streamed by the API only after the permission
/// check and only once the virus check passed; responses are not cached and carry no permanent links.
/// </summary>
internal static class FileEndpoints
{
    /// <summary>Room for the form fields around the file; a larger body is cut off before it is read.</summary>
    private const long FormOverheadBytes = 64 * 1024;

    public static void MapFileEndpoints(this RouteGroupBuilder api)
    {
        var tenant = api.MapTenantGroup().WithTags("Files");

        tenant.MapGet("/patients/{patientId:guid}/files", (Guid patientId, Guid? encounterId, int? tooth, PatientFileService s, CancellationToken ct) =>
                s.ListAsync(patientId, encounterId, tooth, ct))
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetPatientFiles");

        // multipart/form-data: file, category (Xray, Photo, Document), optional encounterId, tooth, description.
        // The BFF checks the CSRF header for every changing request; the API itself has no cookie session.
        tenant.MapPost("/patients/{patientId:guid}/files", async (
                    Guid patientId,
                    IFormFile file,
                    [FromForm] string category,
                    [FromForm] Guid? encounterId,
                    [FromForm] int? tooth,
                    [FromForm] string? description,
                    PatientFileService s,
                    CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return await s.UploadAsync(patientId, file.FileName, content, file.Length, category, encounterId, tooth, description, ct);
                })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(FileFormats.MaxPatientFileBytes + FormOverheadBytes))
            .RequirePermission(Permissions.MedicalRecordsCreate)
            .WithName("UploadPatientFile");

        tenant.MapGet("/files/{fileId:guid}/content", async (Guid fileId, bool? download, PatientFileService s, HttpContext http, CancellationToken ct) =>
                Send(http, await s.OpenAsync(fileId, ct), download == true))
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .RequirePermission(Permissions.MedicalRecordsRead)
            .WithName("GetPatientFileContent");

        tenant.MapPost("/files/{fileId:guid}/withdraw", (Guid fileId, PatientFileWithdrawRequest request, PatientFileService s, CancellationToken ct) =>
                s.WithdrawAsync(fileId, request, ct))
            .RequirePermission(Permissions.MedicalRecordsFinalize)
            .WithName("WithdrawPatientFile");

        tenant.MapGet("/clinic/logo/status", (ClinicLogoService s, CancellationToken ct) => s.GetAsync(ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetClinicLogoStatus");
        tenant.MapGet("/clinic/logo", async (ClinicLogoService s, HttpContext http, CancellationToken ct) => Send(http, await s.OpenAsync(ct), false))
            .Produces(StatusCodes.Status200OK, contentType: "image/png")
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetClinicLogo");
        tenant.MapPost("/clinic/logo", async (IFormFile file, ClinicLogoService s, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return await s.UploadAsync(file.FileName, content, file.Length, ct);
                })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(FileFormats.MaxLogoBytes + FormOverheadBytes))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("UploadClinicLogo");
        tenant.MapDelete("/clinic/logo", (ClinicLogoService s, CancellationToken ct) => s.RemoveAsync(ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("RemoveClinicLogo");
    }

    private static IResult Send(HttpContext http, FileContent file, bool download)
    {
        var headers = http.Response.Headers;
        headers.CacheControl = "no-store";
        headers.XContentTypeOptions = "nosniff";
        headers.ContentDisposition = new ContentDispositionHeaderValue(download ? "attachment" : "inline") { FileNameStar = file.FileName }.ToString();
        return Results.Stream(file.Content, file.ContentType);
    }
}
