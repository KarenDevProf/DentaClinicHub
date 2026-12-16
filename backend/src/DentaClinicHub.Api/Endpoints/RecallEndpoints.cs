using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Patients;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>"Time to invite" worklist for the reception (task 3.9). Inviting leads to a booking, so marks need Appointments.Create.</summary>
internal static class RecallEndpoints
{
    public static void MapRecallEndpoints(this RouteGroupBuilder api)
    {
        var recalls = api.MapTenantGroup().WithTags("Recalls");

        recalls.MapGet("/recalls", (string? view, int? dueWithinDays, RecallService s, CancellationToken ct) =>
                s.ListAsync(view, dueWithinDays ?? 14, ct))
            .RequirePermission(Permissions.AppointmentsRead)
            .WithName("ListRecalls");

        recalls.MapPost("/recalls/{recallId:guid}/contacted", (Guid recallId, RecallMarkRequest request, RecallService s, CancellationToken ct) =>
                s.MarkContactedAsync(recallId, request, ct))
            .RequirePermission(Permissions.AppointmentsCreate)
            .WithName("MarkRecallContacted");

        recalls.MapPost("/recalls/{recallId:guid}/postpone", (Guid recallId, PostponeRecallRequest request, RecallService s, CancellationToken ct) =>
                s.PostponeAsync(recallId, request, ct))
            .RequirePermission(Permissions.AppointmentsCreate)
            .WithName("PostponeRecall");

        recalls.MapPost("/recalls/{recallId:guid}/decline", (Guid recallId, RecallMarkRequest request, RecallService s, CancellationToken ct) =>
                s.DeclineAsync(recallId, request, ct))
            .RequirePermission(Permissions.AppointmentsCreate)
            .WithName("DeclineRecall");

        recalls.MapPost("/recalls/{recallId:guid}/reopen", (Guid recallId, RecallService s, CancellationToken ct) => s.ReopenAsync(recallId, ct))
            .RequirePermission(Permissions.AppointmentsCreate)
            .WithName("ReopenRecall");
    }
}
