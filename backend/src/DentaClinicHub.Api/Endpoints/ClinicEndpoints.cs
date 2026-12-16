using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Clinics;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>Clinic details, branches, non-working days (task 2.1), rooms and chairs (task 2.2), setup checklist (task 2.6). Read: Clinics.Read; change: Clinics.Manage.</summary>
internal static class ClinicEndpoints
{
    public static void MapClinicEndpoints(this RouteGroupBuilder api)
    {
        var clinic = api.MapTenantGroup().WithTags("Clinic");

        clinic.MapGet("/clinic", (ClinicService s, CancellationToken ct) => s.GetClinicAsync(ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetClinic");

        // First-setup checklist on the clinic home page (task 2.6).
        clinic.MapGet("/setup-status", (SetupStatusService s, CancellationToken ct) => s.GetAsync(ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetSetupStatus");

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

        // Rooms and chairs (task 2.2).
        clinic.MapGet("/branches/{branchId:guid}/rooms", (Guid branchId, RoomService s, CancellationToken ct) => s.GetRoomsAsync(branchId, ct))
            .RequirePermission(Permissions.ClinicsRead)
            .WithName("GetRooms");

        clinic.MapPost("/branches/{branchId:guid}/rooms", (Guid branchId, SaveRoomRequest request, RoomService s, CancellationToken ct) =>
                s.CreateRoomAsync(branchId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("CreateRoom");

        clinic.MapPut("/branches/{branchId:guid}/rooms/order", async (Guid branchId, ReorderRequest request, RoomService s, CancellationToken ct) =>
            {
                await s.ReorderRoomsAsync(branchId, request, ct);
                return Results.NoContent();
            })
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("ReorderRooms");

        clinic.MapPut("/rooms/{roomId:guid}", (Guid roomId, SaveRoomRequest request, RoomService s, CancellationToken ct) => s.UpdateRoomAsync(roomId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("UpdateRoom");

        clinic.MapPost("/rooms/{roomId:guid}/archive", (Guid roomId, RoomService s, CancellationToken ct) => s.SetRoomArchivedAsync(roomId, true, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("ArchiveRoom");

        clinic.MapPost("/rooms/{roomId:guid}/restore", (Guid roomId, RoomService s, CancellationToken ct) => s.SetRoomArchivedAsync(roomId, false, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("RestoreRoom");

        clinic.MapPost("/rooms/{roomId:guid}/chairs", (Guid roomId, SaveChairRequest request, RoomService s, CancellationToken ct) =>
                s.CreateChairAsync(roomId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("CreateChair");

        clinic.MapPut("/rooms/{roomId:guid}/chairs/order", async (Guid roomId, ReorderRequest request, RoomService s, CancellationToken ct) =>
            {
                await s.ReorderChairsAsync(roomId, request, ct);
                return Results.NoContent();
            })
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("ReorderChairs");

        clinic.MapPut("/chairs/{chairId:guid}", (Guid chairId, SaveChairRequest request, RoomService s, CancellationToken ct) => s.RenameChairAsync(chairId, request, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("RenameChair");

        clinic.MapPost("/chairs/{chairId:guid}/archive", (Guid chairId, RoomService s, CancellationToken ct) => s.SetChairArchivedAsync(chairId, true, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("ArchiveChair");

        clinic.MapPost("/chairs/{chairId:guid}/restore", (Guid chairId, RoomService s, CancellationToken ct) => s.SetChairArchivedAsync(chairId, false, ct))
            .RequirePermission(Permissions.ClinicsManage)
            .WithName("RestoreChair");
    }
}
