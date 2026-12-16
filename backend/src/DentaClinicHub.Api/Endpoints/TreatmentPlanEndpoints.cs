using DentaClinicHub.Api.Infrastructure;
using DentaClinicHub.Application.Clinical;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.AspNetCore.Mvc;

namespace DentaClinicHub.Api.Endpoints;

/// <summary>
/// Treatment plans (task 4.5, ADR 0027). Read: Treatments.Read (every read is audited). Draft work — a plan, items,
/// order, proposing: Treatments.Create. Approval, cancellation, price changes: Treatments.Update. Booking an item also
/// needs Appointments.Create.
/// </summary>
internal static class TreatmentPlanEndpoints
{
    public static void MapTreatmentPlanEndpoints(this RouteGroupBuilder api)
    {
        var tenant = api.MapTenantGroup().WithTags("TreatmentPlans");

        tenant.MapGet("/patients/{patientId:guid}/treatment-plans", (Guid patientId, TreatmentPlanService s, CancellationToken ct) => s.ListAsync(patientId, ct))
            .RequirePermission(Permissions.TreatmentsRead)
            .WithName("GetTreatmentPlans");
        tenant.MapPost("/patients/{patientId:guid}/treatment-plans", (Guid patientId, CreateTreatmentPlanRequest request, TreatmentPlanService s,
                CancellationToken ct) => s.CreateAsync(patientId, request, ct))
            .RequirePermission(Permissions.TreatmentsCreate)
            .WithName("CreateTreatmentPlan");
        tenant.MapGet("/treatment-plans/options", (Guid? branchId, TreatmentPlanService s, CancellationToken ct) => s.GetOptionsAsync(branchId, ct))
            .RequirePermission(Permissions.TreatmentsRead)
            .WithName("GetTreatmentPlanOptions");

        var plan = tenant.MapGroup("/treatment-plans/{planId:guid}");
        plan.MapPut("/title", (Guid planId, RenameTreatmentPlanRequest request, TreatmentPlanService s, CancellationToken ct) => s.RenameAsync(planId, request, ct))
            .RequirePermission(Permissions.TreatmentsCreate)
            .WithName("RenameTreatmentPlan");
        plan.MapPost("/propose", (Guid planId, TreatmentPlanService s, CancellationToken ct) => s.ProposeAsync(planId, ct))
            .RequirePermission(Permissions.TreatmentsCreate)
            .WithName("ProposeTreatmentPlan");
        plan.MapPost("/return-to-draft", (Guid planId, TreatmentPlanService s, CancellationToken ct) => s.ReturnToDraftAsync(planId, ct))
            .RequirePermission(Permissions.TreatmentsCreate)
            .WithName("ReturnTreatmentPlanToDraft");
        plan.MapPost("/approve", (Guid planId, ApproveTreatmentPlanRequest request, TreatmentPlanService s, CancellationToken ct) =>
                s.ApproveAsync(planId, request, ct))
            .RequirePermission(Permissions.TreatmentsUpdate)
            .WithName("ApproveTreatmentPlan");
        plan.MapPost("/cancel", (Guid planId, TreatmentPlanReasonRequest request, TreatmentPlanService s, CancellationToken ct) =>
                s.CancelAsync(planId, request, ct))
            .RequirePermission(Permissions.TreatmentsUpdate)
            .WithName("CancelTreatmentPlan");
        plan.MapPut("/order", (Guid planId, ReorderTreatmentPlanItemsRequest request, TreatmentPlanService s, CancellationToken ct) =>
                s.ReorderAsync(planId, request, ct))
            .RequirePermission(Permissions.TreatmentsCreate)
            .WithName("ReorderTreatmentPlanItems");
        plan.MapPost("/items", (Guid planId, AddTreatmentPlanItemRequest request, TreatmentPlanService s, CancellationToken ct) =>
                s.AddItemAsync(planId, request, ct))
            .RequirePermission(Permissions.TreatmentsCreate)
            .WithName("AddTreatmentPlanItem");
        plan.MapPut("/items/{itemId:guid}", (Guid planId, Guid itemId, UpdateTreatmentPlanItemRequest request, TreatmentPlanService s,
                CancellationToken ct) => s.UpdateItemAsync(planId, itemId, request, ct))
            .RequirePermission(Permissions.TreatmentsCreate)
            .WithName("UpdateTreatmentPlanItem");
        plan.MapPost("/items/{itemId:guid}/price", (Guid planId, Guid itemId, ChangeTreatmentPlanItemPriceRequest request, TreatmentPlanService s,
                CancellationToken ct) => s.ChangeItemPriceAsync(planId, itemId, request, ct))
            .RequirePermission(Permissions.TreatmentsUpdate)
            .WithName("ChangeTreatmentPlanItemPrice");
        plan.MapPost("/items/{itemId:guid}/cancel", (Guid planId, Guid itemId, TreatmentPlanReasonRequest request, TreatmentPlanService s,
                CancellationToken ct) => s.CancelItemAsync(planId, itemId, request, ct))
            .RequirePermission(Permissions.TreatmentsUpdate)
            .WithName("CancelTreatmentPlanItem");

        // 409 SLOT_UNAVAILABLE like any booking; a retry with the same Idempotency-Key gets the same visit.
        plan.MapPost("/items/{itemId:guid}/book", (
                    Guid planId,
                    Guid itemId,
                    BookTreatmentPlanItemRequest request,
                    [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                    TreatmentPlanService s,
                    CancellationToken ct) => s.BookItemAsync(planId, itemId, request, idempotencyKey, ct))
            .RequirePermission(Permissions.TreatmentsRead)
            .RequirePermission(Permissions.AppointmentsCreate)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("BookTreatmentPlanItem");
    }
}
