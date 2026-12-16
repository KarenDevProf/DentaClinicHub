using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Clinical;

/// <summary>
/// The patient's dental chart (task 4.3, ADR 0025): each save adds a version of one tooth (append-only, encrypted), the
/// chart "as of" a moment is the latest version of each tooth up to it, and every read is audited without content.
/// </summary>
public sealed class DentalChartService(
    IAppDbContext db,
    ITenantContext tenantContext,
    IPatientDataProtector protector,
    IResourceLocks locks,
    TimeProvider clock)
{
    public const string AuditEntityType = "DentalChart";

    public static DentalChartCatalogResponse Catalog { get; } = new(
        [.. ToothConditionType.All.Select(c => new ConditionTypeDto(c.Code, c.Kind.ToString(), c.OnSurfaces))],
        [.. Fdi.PermanentTeeth.Concat(Fdi.PrimaryTeeth).Select(t => new ToothSurfacesDto(t, Fdi.IsPrimary(t), Fdi.SurfacesOf(t)))]);

    public async Task<DentalChartResponse> GetAsync(Guid patientId, DateTimeOffset? atUtc, CancellationToken cancellationToken)
    {
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var at = atUtc ?? clock.GetUtcNow();
        var upTo = db.ToothRecords.AsNoTracking().Where(r => r.PatientId == patientId && r.RecordedAtUtc <= at);
        var latest = await upTo.Where(r => r.Version == upTo.Where(x => x.Tooth == r.Tooth).Max(x => x.Version))
            .OrderBy(r => r.Tooth).ToListAsync(cancellationToken).ConfigureAwait(false);
        await AuditReadAsync(patientId, "Viewed", cancellationToken).ConfigureAwait(false);
        return new DentalChartResponse(at, await ToDtosAsync(latest, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Every version of one tooth, newest first.</summary>
    public async Task<IReadOnlyList<ToothRecordDto>> GetHistoryAsync(Guid patientId, int tooth, CancellationToken cancellationToken)
    {
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        EnsureTooth(tooth);
        var records = await db.ToothRecords.AsNoTracking().Where(r => r.PatientId == patientId && r.Tooth == tooth)
            .OrderByDescending(r => r.Version).ToListAsync(cancellationToken).ConfigureAwait(false);
        await AuditReadAsync(patientId, "ToothHistoryViewed", cancellationToken).ConfigureAwait(false);
        return await ToDtosAsync(records, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Adds a version of the tooth on top of <see cref="SaveToothRequest.BasedOnVersion"/>.</summary>
    public async Task<ToothRecordDto> SaveAsync(Guid patientId, int tooth, SaveToothRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");
        EnsureTooth(tooth);
        var state = new ToothState(tooth, (request.Conditions ?? []).Select(c => new ToothCondition(c.Code, c.Surfaces ?? [])), request.Note);

        var record = await locks.RunLockedAsync([LockKeys.Tooth(tenantId, patientId, tooth)], async ct =>
        {
            var patient = await db.Patients.SingleOrDefaultAsync(p => p.Id == patientId, ct).ConfigureAwait(false) ?? throw new NotFoundException();
            if (patient.IsArchived)
            {
                throw new DomainValidationException("patient", ValidationCodes.Archived, "The card is archived; restore it first.");
            }

            if (request.EncounterId is { } encounterId)
            {
                // Recorded at a visit: the visit must be this patient's and still open.
                var encounter = await db.Encounters.AsNoTracking().SingleOrDefaultAsync(e => e.Id == encounterId && e.PatientId == patientId, ct).ConfigureAwait(false)
                    ?? throw new DomainValidationException("encounterId", ValidationCodes.NotFound, "No such visit of this patient.");
                if (encounter.Status != EncounterStatus.Open)
                {
                    throw new DomainValidationException("encounterId", ValidationCodes.InvalidTransition, "The visit is completed.");
                }
            }

            var current = await db.ToothRecords.Where(r => r.PatientId == patientId && r.Tooth == tooth)
                .MaxAsync(r => (int?)r.Version, ct).ConfigureAwait(false) ?? 0;
            if (current != request.BasedOnVersion)
            {
                throw new DbUpdateConcurrencyException("The tooth was changed by someone else.");
            }

            var added = new ToothRecord(tenantId, patientId, tooth, current + 1, Write(state), request.EncounterId, request.Reason,
                tenantContext.UserId, clock.GetUtcNow());
            db.ToothRecords.Add(added);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return added;
        }, cancellationToken).ConfigureAwait(false);

        return (await ToDtosAsync([record], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>
    /// Adds the condition a done procedure leaves on the tooth (task 4.4) as a new version at the visit. Called inside the
    /// caller's tooth lock and saved with the procedure.
    /// </summary>
    internal async Task AddProcedureEffectAsync(Encounter encounter, int tooth, string effect, IReadOnlyCollection<string> surfaces, string? note,
        DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var latest = await db.ToothRecords.AsNoTracking().Where(r => r.PatientId == encounter.PatientId && r.Tooth == tooth)
            .OrderByDescending(r => r.Version).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var current = latest is null ? new ToothState(tooth, [], null) : ToState(tooth, Read(latest.ProtectedContent));
        var next = current.AfterProcedure(effect, surfaces, note ?? current.Note);
        db.ToothRecords.Add(new ToothRecord(encounter.TenantId, encounter.PatientId, tooth, (latest?.Version ?? 0) + 1, Write(next), encounter.Id, null,
            tenantContext.UserId, nowUtc));
    }

    /// <summary>The visit's effect on the chart ("before/after", task 4.4): each tooth it changed, before and after.</summary>
    public async Task<IReadOnlyList<ToothChangeDto>> GetEncounterChangesAsync(Guid encounterId, CancellationToken cancellationToken)
    {
        var encounter = await db.Encounters.AsNoTracking().SingleOrDefaultAsync(e => e.Id == encounterId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        var atVisit = await db.ToothRecords.AsNoTracking().Where(r => r.EncounterId == encounterId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var changes = new List<ToothChangeDto>();
        foreach (var group in atVisit.GroupBy(r => r.Tooth).OrderBy(g => g.Key))
        {
            var after = group.MaxBy(r => r.Version)!;
            var first = group.Min(r => r.Version);
            var before = await db.ToothRecords.AsNoTracking()
                .Where(r => r.PatientId == encounter.PatientId && r.Tooth == group.Key && r.Version < first)
                .OrderByDescending(r => r.Version).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            var dtos = await ToDtosAsync(before is null ? [after] : [before, after], cancellationToken).ConfigureAwait(false);
            changes.Add(new ToothChangeDto(group.Key, before is null ? null : dtos[0], dtos[^1]));
        }

        await AuditReadAsync(encounter.PatientId, "VisitChangesViewed", cancellationToken).ConfigureAwait(false);
        return changes;
    }

    private static ToothState ToState(int tooth, Stored s) =>
        new(tooth, s.Conditions.Select(c => new ToothCondition(c.Code, c.Surfaces)), s.Note);

    private static void EnsureTooth(int tooth)
    {
        if (!Fdi.IsValid(tooth))
        {
            throw new DomainValidationException("tooth", ValidationCodes.Invalid, "Not an FDI tooth number.");
        }
    }

    private async Task EnsurePatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }
    }

    /// <summary>Reading the chart is a read of medical data (spec 22): who, when, which card; never the content.</summary>
    private async Task AuditReadAsync(Guid patientId, string action, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");
        db.AuditLog.Add(new AuditLogEntry(tenantId, tenantContext.UserId, action, AuditEntityType, patientId.ToString(),
            clock.GetUtcNow(), System.Diagnostics.Activity.Current?.TraceId.ToString(), null));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ToothRecordDto>> ToDtosAsync(IReadOnlyList<ToothRecord> records, CancellationToken cancellationToken)
    {
        var ids = records.Where(r => r.AuthorUserId is not null).Select(r => r.AuthorUserId!.Value).Distinct().ToList();
        var names = ids.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        return [.. records.Select(r =>
        {
            var s = Read(r.ProtectedContent);
            return new ToothRecordDto(r.Tooth, r.Version, [.. s.Conditions.Select(c => new ToothConditionDto(c.Code, c.Surfaces))], s.Note,
                r.EncounterId, r.Reason, r.AuthorUserId is { } a && names.TryGetValue(a, out var n) ? n : null, r.RecordedAtUtc);
        })];
    }

    private string Write(ToothState s) => protector.Protect(JsonSerializer.Serialize(
        new Stored([.. s.Conditions.Select(c => new StoredCondition(c.Code, [.. c.Surfaces]))], s.Note)));

    private Stored Read(string protectedContent) =>
        JsonSerializer.Deserialize<Stored>(protector.Unprotect(protectedContent)) ?? throw new InvalidOperationException("Empty tooth record.");

    /// <summary>The stored shape (encrypted as a whole); new fields must be optional so old versions still read.</summary>
    private sealed record StoredCondition(string Code, List<string> Surfaces);

    private sealed record Stored(List<StoredCondition> Conditions, string? Note);
}
