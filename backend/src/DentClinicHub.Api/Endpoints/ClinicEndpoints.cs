using DentClinicHub.Api.Infrastructure;
using DentClinicHub.Application.Clinics;
using DentClinicHub.Contracts.Clinics;
using DentClinicHub.Domain.Tenancy;

namespace DentClinicHub.Api.Endpoints;

/// <summary>Clinic details, branches and non-working days (task 2.1). Read: Clinics.Read; change: Clinics.Manage.</summary>
internal static class ClinicEndpoints
{
    public static void MapClinicEndpoints(this RouteGroupBuilder api)
    {
        var clinic = api.MapTenantGroup().WithTags("Clinic");

        clinic.MapGet("/clinic", (ClinicService s, CancellationToken ct) => s.GetClinicAsync(ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetClinic");

        clinic.MapPut("/clinic", (UpdateClinicRequest request, ClinicService s, CancellationToken ct) => s.UpdateClinicAsync(request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("UpdateClinic");

        clinic.MapGet("/branches", (ClinicService s, CancellationToken ct) => s.GetBranchesAsync(ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetBranches");

        clinic.MapPost("/branches", (SaveBranchRequest request, ClinicService s, CancellationToken ct) => s.CreateBranchAsync(request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("CreateBranch");

        clinic.MapGet("/branches/{branchId:guid}", (Guid branchId, ClinicService s, CancellationToken ct) => s.GetBranchAsync(branchId, ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetBranch");

        clinic.MapPut("/branches/{branchId:guid}", (Guid branchId, SaveBranchRequest request, ClinicService s, CancellationToken ct) =>
                s.UpdateBranchAsync(branchId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("UpdateBranch");

        clinic.MapPost("/branches/{branchId:guid}/archive", (Guid branchId, ClinicService s, CancellationToken ct) => s.ArchiveBranchAsync(branchId, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("ArchiveBranch");

        clinic.MapPost("/branches/{branchId:guid}/restore", (Guid branchId, ClinicService s, CancellationToken ct) => s.RestoreBranchAsync(branchId, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("RestoreBranch");

        clinic.MapGet("/closure-days", (DateOnly from, DateOnly to, ClinicService s, CancellationToken ct) => s.GetClosureDaysAsync(from, to, ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetClosureDays");

        clinic.MapPost("/closure-days", (CreateClosureDayRequest request, ClinicService s, CancellationToken ct) => s.CreateClosureDayAsync(request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("CreateClosureDay");

        clinic.MapDelete("/closure-days/{closureId:guid}", async (Guid closureId, ClinicService s, CancellationToken ct) =>
            {
                await s.DeleteClosureDayAsync(closureId, ct);
                return Results.NoContent();
            })
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("DeleteClosureDay");
    }
}
