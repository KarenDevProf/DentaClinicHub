using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Clinical;

/// <summary>
/// Diagnoses and done procedures of a visit (task 4.4, ADR 0026). Both are added only while the visit is open and never
/// edited: a mistake is withdrawn or voided with a reason. A procedure on a tooth whose service has a chart condition
/// adds a version of that tooth, and every procedure is handed to billing through the outbox.
/// </summary>
public sealed class TreatmentService(
    IAppDbContext db,
    ITenantContext tenantContext,
    IPatientDataProtector protector,
    IResourceLocks locks,
    DentalChartService chart,
    TreatmentPlanService plans,
    TimeProvider clock)
{
    public const string AuditEntityType = "EncounterTreatment";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<EncounterTreatmentResponse> GetAsync(Guid encounterId, CancellationToken cancellationToken)
    {
        _ = await LoadEncounterAsync(encounterId, cancellationToken).ConfigureAwait(false);
        var response = await ToResponseAsync(encounterId, cancellationToken).ConfigureAwait(false);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");
        db.AuditLog.Add(new AuditLogEntry(tenantId, tenantContext.UserId, "Viewed", AuditEntityType, encounterId.ToString(),
            clock.GetUtcNow(), System.Diagnostics.Activity.Current?.TraceId.ToString(), null));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return response;
    }

    public async Task<EncounterTreatmentResponse> AddDiagnosisAsync(Guid encounterId, AddDiagnosisRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var encounter = await LoadOpenEncounterAsync(encounterId, cancellationToken).ConfigureAwait(false);
        var (code, text) = Diagnosis.Validate(request.Code, request.Text);
        db.Diagnoses.Add(new Diagnosis(encounter.TenantId, encounter.PatientId, encounter.Id, request.Tooth,
            protector.Protect(JsonSerializer.Serialize(new StoredDiagnosis(code, text), Json)), tenantContext.UserId, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(encounterId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A wrong diagnosis is withdrawn with a reason, also after the visit; it stays visible.</summary>
    public async Task<EncounterTreatmentResponse> WithdrawDiagnosisAsync(Guid encounterId, Guid diagnosisId, WithdrawRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var diagnosis = await db.Diagnoses.SingleOrDefaultAsync(d => d.Id == diagnosisId && d.EncounterId == encounterId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        diagnosis.Withdraw(request.Reason, tenantContext.UserId, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(encounterId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<EncounterTreatmentResponse> AddProcedureAsync(Guid encounterId, AddProcedureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");
        var encounter = await LoadOpenEncounterAsync(encounterId, cancellationToken).ConfigureAwait(false);
        List<string> lockKeys = request.Tooth is { } t && Fdi.IsValid(t)
            ? [LockKeys.Tooth(tenantId, encounter.PatientId, t)]
            : [$"dch:{tenantId:N}:encounter:{encounterId:N}"];
        if (request.TreatmentPlanItemId is { } itemId
            && await db.TreatmentPlanItems.AsNoTracking().Where(i => i.Id == itemId).Select(i => (Guid?)i.PlanId)
                .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false) is { } planId)
        {
            lockKeys.Add(LockKeys.TreatmentPlan(tenantId, planId));
        }

        await locks.RunLockedAsync(lockKeys, async ct =>
        {
            var service = await db.Services.AsNoTracking().SingleOrDefaultAsync(s => s.Id == request.ServiceId, ct).ConfigureAwait(false);
            if (service is null || service.IsArchived)
            {
                throw new DomainValidationException("serviceId", ValidationCodes.NotFound, "No such active service.");
            }

            var now = clock.GetUtcNow();
            var procedure = new Procedure(tenantId, encounter.PatientId, encounter.Id, service.Id, encounter.DoctorId, request.Tooth,
                [.. (request.Surfaces ?? []).Distinct(StringComparer.Ordinal)], tenantContext.UserId, now);
            db.Procedures.Add(procedure);
            if (request.TreatmentPlanItemId is { } planItemId)
            {
                await plans.CompleteItemAsync(planItemId, procedure, ct).ConfigureAwait(false);
            }

            if (procedure.Tooth is { } tooth && service.ChartCondition is { } effect)
            {
                await chart.AddProcedureEffectAsync(encounter, tooth, effect, procedure.SurfaceList, request.Note, now, ct).ConfigureAwait(false);
            }

            // In the same transaction: billing (phase 5) gets every done procedure exactly once. Ids only.
            db.OutboxMessages.Add(new OutboxMessage(tenantId, ProcedurePerformedEvent.Type,
                JsonSerializer.Serialize(new ProcedurePerformedEvent(procedure.Id, encounter.Id, encounter.PatientId, service.Id, encounter.DoctorId), Json), now));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return procedure.Id;
        }, cancellationToken).ConfigureAwait(false);

        return await ToResponseAsync(encounterId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A procedure recorded by mistake is voided with a reason while the visit is open (before billing). The dental chart
    /// is corrected by the doctor as a new tooth version: what was on the tooth before is not guessed.
    /// </summary>
    public async Task<EncounterTreatmentResponse> VoidProcedureAsync(Guid encounterId, Guid procedureId, WithdrawRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var encounter = await LoadOpenEncounterAsync(encounterId, cancellationToken).ConfigureAwait(false);
        var planId = await db.TreatmentPlanItems.AsNoTracking().Where(i => i.ProcedureId == procedureId).Select(i => (Guid?)i.PlanId)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        await locks.RunLockedAsync(planId is { } p ? [LockKeys.TreatmentPlan(encounter.TenantId, p)] : [$"dch:{encounter.TenantId:N}:encounter:{encounterId:N}"], async ct =>
        {
            var procedure = await db.Procedures.SingleOrDefaultAsync(x => x.Id == procedureId && x.EncounterId == encounterId, ct).ConfigureAwait(false)
                ?? throw new NotFoundException();
            var now = clock.GetUtcNow();
            procedure.Void(request.Reason, tenantContext.UserId, now);
            await plans.ReopenItemAsync(procedure.Id, now, ct).ConfigureAwait(false);
            db.OutboxMessages.Add(new OutboxMessage(encounter.TenantId, ProcedureVoidedEvent.Type,
                JsonSerializer.Serialize(new ProcedureVoidedEvent(procedure.Id, encounter.Id), Json), now));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(encounterId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Encounter> LoadEncounterAsync(Guid encounterId, CancellationToken cancellationToken) =>
        await db.Encounters.AsNoTracking().SingleOrDefaultAsync(e => e.Id == encounterId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private async Task<Encounter> LoadOpenEncounterAsync(Guid encounterId, CancellationToken cancellationToken)
    {
        var encounter = await LoadEncounterAsync(encounterId, cancellationToken).ConfigureAwait(false);
        return encounter.Status == EncounterStatus.Open
            ? encounter
            : throw new DomainValidationException("encounter", ValidationCodes.InvalidTransition, "The visit is completed.");
    }

    private async Task<EncounterTreatmentResponse> ToResponseAsync(Guid encounterId, CancellationToken cancellationToken)
    {
        var diagnoses = await db.Diagnoses.AsNoTracking().Where(d => d.EncounterId == encounterId)
            .OrderBy(d => d.CreatedAtUtc).ToListAsync(cancellationToken).ConfigureAwait(false);
        var procedures = await (from p in db.Procedures.AsNoTracking()
                                join s in db.Services.AsNoTracking() on p.ServiceId equals s.Id
                                join m in db.Memberships.AsNoTracking() on p.DoctorId equals m.Id
                                join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                                where p.EncounterId == encounterId
                                orderby p.PerformedAtUtc
                                select new
                                {
                                    p,
                                    s.Name,
                                    s.ChartCondition,
                                    Doctor = u.DisplayName,
                                    ItemId = db.TreatmentPlanItems.Where(i => i.ProcedureId == p.Id).Select(i => (Guid?)i.Id).FirstOrDefault(),
                                })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var userIds = diagnoses.SelectMany(d => new[] { d.CreatedByUserId, d.WithdrawnByUserId })
            .Concat(procedures.Select(x => x.p.PerformedByUserId))
            .Where(u => u is not null).Select(u => u!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        string? Name(Guid? id) => id is { } v && names.TryGetValue(v, out var n) ? n : null;

        return new EncounterTreatmentResponse(
            [.. diagnoses.Select(d =>
            {
                var s = JsonSerializer.Deserialize<StoredDiagnosis>(protector.Unprotect(d.ProtectedContent), Json)
                    ?? throw new InvalidOperationException("Empty diagnosis.");
                return new DiagnosisDto(d.Id, d.EncounterId, d.Tooth, s.Code, s.Text, Name(d.CreatedByUserId), d.CreatedAtUtc,
                    d.WithdrawnAtUtc, Name(d.WithdrawnByUserId), d.WithdrawnReason);
            })],
            [.. procedures.Select(x => new ProcedureDto(x.p.Id, x.p.EncounterId, x.p.ServiceId, x.Name, x.p.Tooth, x.p.SurfaceList,
                x.p.Tooth is null ? null : x.ChartCondition, x.Doctor, Name(x.p.PerformedByUserId), x.p.PerformedAtUtc, x.p.VoidedAtUtc, x.p.VoidReason, x.ItemId))]);
    }

    /// <summary>The stored shape (encrypted as a whole); new fields must be optional so old rows still read.</summary>
    private sealed record StoredDiagnosis(string? Code, string? Text);
}
