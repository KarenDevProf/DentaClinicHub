using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Patients;

/// <summary>
/// "Time to invite" worklist (v2.1 §4, task 3.9, ADR 0019). Items are kept by <see cref="RecalculateAsync"/> (Worker:
/// after a completed visit and every night); the list itself is read live, so a newly booked visit removes the patient
/// at once. A treatment plan item with its own interval is a rule too (task 4.5).
/// </summary>
public sealed class RecallService(IAppDbContext db, ITenantContext tenantContext, TimeProvider clock)
{
    public const int MaxItems = 200;
    public const int MaxDueWithinDays = 90;

    public const string ViewDue = "due";
    public const string ViewPostponed = "postponed";
    public const string ViewDeclined = "declined";

    /// <summary>
    /// Brings the items of the current clinic (or of one patient) in line with the catalog's recall rules and the
    /// completed visits. Safe to run again at any time. Returns the number of items kept.
    /// </summary>
    public async Task<int> RecalculateAsync(Guid? patientId, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        var rules = await db.Services.AsNoTracking()
            .Where(s => s.RecallIntervalMonths != null)
            .ToDictionaryAsync(s => s.Id, s => s.RecallIntervalMonths!.Value, cancellationToken).ConfigureAwait(false);
        var ruleIds = rules.Keys.ToList();

        var visits = ruleIds.Count == 0
            ? []
            : await (from item in db.AppointmentServices.AsNoTracking()
                     join a in db.Appointments.AsNoTracking() on item.AppointmentId equals a.Id
                     where a.Status == AppointmentStatus.Completed
                           && a.PatientId != null
                           && ruleIds.Contains(item.ServiceId)
                           && (patientId == null || a.PatientId == patientId)
                     select new CompletedVisit(a.PatientId!.Value, item.ServiceId, a.Id, a.StartAtUtc, null))
                .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Task 4.5: a plan item with its own interval, done at a completed visit, is a rule for that patient and service.
        var planVisits = await (from i in db.TreatmentPlanItems.AsNoTracking()
                                join p in db.Procedures.AsNoTracking() on i.ProcedureId equals p.Id
                                join e in db.Encounters.AsNoTracking() on p.EncounterId equals e.Id
                                join a in db.Appointments.AsNoTracking() on e.AppointmentId equals a.Id
                                where i.RecallIntervalMonths != null
                                      && i.Status == Domain.Clinical.TreatmentPlanItemStatus.Completed
                                      && p.VoidedAtUtc == null
                                      && a.Status == AppointmentStatus.Completed
                                      && (patientId == null || i.PatientId == patientId)
                                select new CompletedVisit(i.PatientId, i.ServiceId, a.Id, a.StartAtUtc, i.RecallIntervalMonths))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // The latest visit per patient and service; on the same visit the plan item's interval wins over the service's.
        var latest = visits.Concat(planVisits)
            .GroupBy(v => (v.PatientId, v.ServiceId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.StartAtUtc).ThenByDescending(v => v.ItemIntervalMonths is not null)
                .ThenByDescending(v => v.AppointmentId).First());

        var existing = await db.PatientRecalls
            .Where(r => patientId == null || r.PatientId == patientId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var recall in existing)
        {
            if (latest.Remove((recall.PatientId, recall.ServiceId), out var visit))
            {
                recall.Sync(visit.AppointmentId, visit.StartAtUtc, visit.ItemIntervalMonths ?? rules[recall.ServiceId]);
            }
            else
            {
                // The rule was removed from the service (or the visit is no longer completed): nothing to invite for.
                db.PatientRecalls.Remove(recall);
            }
        }

        foreach (var visit in latest.Values)
        {
            db.PatientRecalls.Add(new PatientRecall(tenantId, visit.PatientId, visit.ServiceId, visit.AppointmentId, visit.StartAtUtc, visit.ItemIntervalMonths ?? rules[visit.ServiceId]));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await db.PatientRecalls.CountAsync(r => patientId == null || r.PatientId == patientId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// due: open or contacted items due within <paramref name="dueWithinDays"/>, and postponed ones whose date came.
    /// postponed / declined: the other two lists. Patients with a future visit or an archived card are never listed.
    /// </summary>
    public async Task<RecallListResponse> ListAsync(string? view, int dueWithinDays, CancellationToken cancellationToken)
    {
        if (dueWithinDays is < 0 or > MaxDueWithinDays)
        {
            throw new DomainValidationException("dueWithinDays", ValidationCodes.Invalid, $"Use 0–{MaxDueWithinDays} days.");
        }

        var now = clock.GetUtcNow();
        var horizon = now.AddDays(dueWithinDays);
        var items = Visible(now);
        items = (view ?? ViewDue) switch
        {
            ViewDue => items.Where(r =>
                ((r.Status == RecallStatus.Open || r.Status == RecallStatus.Contacted) && r.DueAtUtc <= horizon)
                || (r.Status == RecallStatus.Postponed && r.PostponedUntilUtc <= now)),
            ViewPostponed => items.Where(r => r.Status == RecallStatus.Postponed && r.PostponedUntilUtc > now),
            ViewDeclined => items.Where(r => r.Status == RecallStatus.Declined),
            _ => throw new DomainValidationException("view", ValidationCodes.Invalid, "Use due, postponed or declined."),
        };

        var total = await items.CountAsync(cancellationToken).ConfigureAwait(false);
        var ordered = view == ViewPostponed
            ? items.OrderBy(r => r.PostponedUntilUtc).ThenBy(r => r.Id)
            : items.OrderBy(r => r.DueAtUtc).ThenBy(r => r.Id);
        var page = await ordered.Take(MaxItems).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new RecallListResponse(await ToResponsesAsync(page, cancellationToken).ConfigureAwait(false), total);
    }

    public Task<RecallItemResponse> MarkContactedAsync(Guid recallId, RecallMarkRequest request, CancellationToken cancellationToken) =>
        UpdateAsync(recallId, (r, now) => r.MarkContacted(request?.Note, tenantContext.UserId, now), cancellationToken);

    public Task<RecallItemResponse> DeclineAsync(Guid recallId, RecallMarkRequest request, CancellationToken cancellationToken) =>
        UpdateAsync(recallId, (r, now) => r.Decline(request?.Note, tenantContext.UserId, now), cancellationToken);

    public Task<RecallItemResponse> ReopenAsync(Guid recallId, CancellationToken cancellationToken) =>
        UpdateAsync(recallId, (r, now) => r.Reopen(tenantContext.UserId, now), cancellationToken);

    public async Task<RecallItemResponse> PostponeAsync(Guid recallId, PostponeRecallRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var zone = await ClinicTimeZoneAsync(cancellationToken).ConfigureAwait(false);
        var untilUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(request.Until.ToDateTime(TimeOnly.MinValue), zone), TimeSpan.Zero);
        return await UpdateAsync(recallId, (r, now) => r.Postpone(untilUtc, request.Note, tenantContext.UserId, now), cancellationToken).ConfigureAwait(false);
    }

    private IQueryable<PatientRecall> Visible(DateTimeOffset now) =>
        from r in db.PatientRecalls.AsNoTracking()
        join p in db.Patients on r.PatientId equals p.Id
        where !p.IsArchived
              && !db.Appointments.Any(a => a.PatientId == r.PatientId
                                           && a.EndAtUtc > now
                                           && (a.Status == AppointmentStatus.Scheduled || a.Status == AppointmentStatus.Confirmed
                                               || a.Status == AppointmentStatus.Arrived || a.Status == AppointmentStatus.InProgress))
        select r;

    private async Task<RecallItemResponse> UpdateAsync(Guid recallId, Action<PatientRecall, DateTimeOffset> change, CancellationToken cancellationToken)
    {
        var recall = await db.PatientRecalls.SingleOrDefaultAsync(r => r.Id == recallId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        change(recall, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToResponsesAsync([recall], cancellationToken).ConfigureAwait(false))[0];
    }

    private async Task<IReadOnlyList<RecallItemResponse>> ToResponsesAsync(IReadOnlyList<PatientRecall> recalls, CancellationToken cancellationToken)
    {
        var patientIds = recalls.Select(r => r.PatientId).Distinct().ToList();
        var serviceIds = recalls.Select(r => r.ServiceId).Distinct().ToList();
        var userIds = recalls.Where(r => r.LastContactByUserId != null).Select(r => r.LastContactByUserId!.Value).Distinct().ToList();
        var patients = await db.Patients.AsNoTracking().Where(p => patientIds.Contains(p.Id))
            .Select(p => new { p.Id, p.PatientNumber, p.LastName, p.FirstName, p.MiddleName, p.Phone })
            .ToDictionaryAsync(p => p.Id, cancellationToken).ConfigureAwait(false);
        var services = await db.Services.AsNoTracking().Where(s => serviceIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken).ConfigureAwait(false);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);

        return [.. recalls.Select(r =>
        {
            var p = patients[r.PatientId];
            var name = p.MiddleName is null ? $"{p.LastName} {p.FirstName}" : $"{p.LastName} {p.FirstName} {p.MiddleName}";
            return new RecallItemResponse(
                r.Id, r.PatientId, p.PatientNumber, name, p.Phone, r.ServiceId, services[r.ServiceId],
                r.LastVisitAtUtc, r.DueAtUtc, r.Status.ToString(), r.PostponedUntilUtc, r.LastContactAtUtc,
                r.LastContactByUserId is { } u && users.TryGetValue(u, out var n) ? n : null,
                r.Note);
        })];
    }

    private async Task<TimeZoneInfo> ClinicTimeZoneAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        var id = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.TimeZoneId).SingleAsync(cancellationToken).ConfigureAwait(false);
        return TimeZoneInfo.FindSystemTimeZoneById(id);
    }

    private Guid RequireTenant() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    private sealed record CompletedVisit(Guid PatientId, Guid ServiceId, Guid AppointmentId, DateTimeOffset StartAtUtc, int? ItemIntervalMonths);
}
