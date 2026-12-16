using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Scheduling;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Clinical;

/// <summary>
/// Treatment plans of a patient (task 4.5, ADR 0027). Every change runs under a lock of the plan and adds a history row;
/// prices come from the price list and can be changed before approval, after it only with a reason. Items are booked
/// through <see cref="BookingService"/> and done by a procedure of a visit (<see cref="TreatmentService"/>).
/// </summary>
public sealed class TreatmentPlanService(
    IAppDbContext db,
    ITenantContext tenantContext,
    IPatientDataProtector protector,
    IResourceLocks locks,
    BookingService booking,
    TimeProvider clock)
{
    public const string AuditEntityType = "TreatmentPlans";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly AppointmentStatus[] RebookableAfter = [AppointmentStatus.Cancelled, AppointmentStatus.NoShow];

    private int _historyTicks;

    public async Task<TreatmentPlanListResponse> ListAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }

        var plans = await db.TreatmentPlans.AsNoTracking().Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.CreatedAtUtc).ToListAsync(cancellationToken).ConfigureAwait(false);
        var response = new TreatmentPlanListResponse(await ToDtosAsync(plans, cancellationToken).ConfigureAwait(false));
        db.AuditLog.Add(new AuditLogEntry(RequireTenant(), tenantContext.UserId, "Viewed", AuditEntityType, patientId.ToString(),
            clock.GetUtcNow(), System.Diagnostics.Activity.Current?.TraceId.ToString(), null));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return response;
    }

    public async Task<TreatmentPlanOptionsResponse> GetOptionsAsync(Guid? branchId, CancellationToken cancellationToken)
    {
        var services = await db.Services.AsNoTracking().Where(s => !s.IsArchived).OrderBy(s => s.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var prices = (await db.ServicePrices.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(p => p.ServiceId);
        var now = clock.GetUtcNow();
        var doctors = await DoctorsAsync(cancellationToken).ConfigureAwait(false);
        return new TreatmentPlanOptionsResponse(
            [.. services.Select(s => new TreatmentPlanServiceOption(s.Id, s.Name, ServicePrice.EffectiveAt(prices[s.Id], branchId, now)?.Amount, s.RecallIntervalMonths))],
            [.. doctors.OrderBy(d => d.Value, StringComparer.CurrentCulture).Select(d => new TreatmentPlanDoctorOption(d.Key, d.Value))]);
    }

    public async Task<TreatmentPlanDto> CreateAsync(Guid patientId, CreateTreatmentPlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = RequireTenant();
        var patient = await db.Patients.AsNoTracking().SingleOrDefaultAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        if (patient.IsArchived)
        {
            throw new DomainValidationException("patientId", ValidationCodes.Archived, "The patient card is archived.");
        }

        if (request.BranchId is { } branchId && !await db.Branches.AnyAsync(b => b.Id == branchId, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("branchId", ValidationCodes.Invalid, "Unknown branch.");
        }

        var now = clock.GetUtcNow();
        var plan = new TreatmentPlan(tenantId, patientId, request.BranchId, ProtectTitle(request.Title), tenantContext.UserId, now);
        db.TreatmentPlans.Add(plan);
        db.TreatmentPlanChanges.Add(new TreatmentPlanChange(tenantId, plan.Id, null, TreatmentPlanChange.Created, tenantContext.UserId, now));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(plan.Id, cancellationToken).ConfigureAwait(false);
    }

    public Task<TreatmentPlanDto> RenameAsync(Guid planId, RenameTreatmentPlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(planId, (plan, _, _) =>
        {
            plan.SetContent(ProtectTitle(request.Title));
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<TreatmentPlanDto> ProposeAsync(Guid planId, CancellationToken cancellationToken) =>
        ChangeAsync(planId, (plan, items, now) =>
        {
            plan.Propose(items);
            History(plan, null, TreatmentPlanChange.Proposed, now);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task<TreatmentPlanDto> ReturnToDraftAsync(Guid planId, CancellationToken cancellationToken) =>
        ChangeAsync(planId, (plan, _, now) =>
        {
            plan.ReturnToDraft();
            History(plan, null, TreatmentPlanChange.ReturnedToDraft, now);
            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>Records the patient's agreement to the plan and its total at this moment.</summary>
    public Task<TreatmentPlanDto> ApproveAsync(Guid planId, ApproveTreatmentPlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var note = Domain.Clinics.FieldRules.Optional("note", request.Note, TreatmentPlan.ReasonMaxLength);
        return ChangeAsync(planId, (plan, items, now) =>
        {
            plan.Approve(tenantContext.UserId, now);
            var total = items.Where(i => i.Status != TreatmentPlanItemStatus.Cancelled).Sum(i => i.Total);
            History(plan, null, TreatmentPlanChange.Approved, now, newAmount: total, reason: note);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Booked visits stay in the calendar; the reception cancels them there if needed.</summary>
    public Task<TreatmentPlanDto> CancelAsync(Guid planId, TreatmentPlanReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(planId, (plan, _, now) =>
        {
            var reason = plan.Cancel(request.Reason);
            History(plan, null, TreatmentPlanChange.Cancelled, now, reason: reason);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<TreatmentPlanDto> AddItemAsync(Guid planId, AddTreatmentPlanItemRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(planId, async (plan, items, now) =>
        {
            plan.EnsureEditable();
            if (items.Count >= TreatmentPlan.MaxItems)
            {
                throw new DomainValidationException("items", ValidationCodes.TooMany, $"At most {TreatmentPlan.MaxItems} items.");
            }

            var service = await db.Services.AsNoTracking().SingleOrDefaultAsync(s => s.Id == request.ServiceId, cancellationToken).ConfigureAwait(false);
            if (service is null || service.IsArchived)
            {
                throw new DomainValidationException("serviceId", ValidationCodes.NotFound, "No such active service.");
            }

            var prices = await db.ServicePrices.AsNoTracking().Where(p => p.ServiceId == service.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
            var price = ServicePrice.EffectiveAt(prices, plan.BranchId, now)
                ?? throw new DomainValidationException("serviceId", ValidationCodes.Required, "The service has no price in the price list.");
            await EnsureDoctorAsync(request.DoctorId, cancellationToken).ConfigureAwait(false);

            var item = new TreatmentPlanItem(plan.TenantId, plan, service.Id, request.Tooth, request.Surfaces, price.Amount,
                items.Count == 0 ? 1 : items.Max(i => i.Sequence) + 1);
            item.SetPrice(price.Amount, request.Discount ?? 0);
            item.SetDetails(ProtectDescription(request.Description), request.DoctorId, request.RecallIntervalMonths);
            db.TreatmentPlanItems.Add(item);
            History(plan, item.Id, TreatmentPlanChange.ItemAdded, now, newAmount: item.Price, newDiscount: item.Discount);
        }, cancellationToken);
    }

    public Task<TreatmentPlanDto> UpdateItemAsync(Guid planId, Guid itemId, UpdateTreatmentPlanItemRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(planId, async (plan, items, _) =>
        {
            plan.EnsureNotClosed();
            var item = Find(items, itemId);
            await EnsureDoctorAsync(request.DoctorId, cancellationToken).ConfigureAwait(false);
            item.SetDetails(ProtectDescription(request.Description), request.DoctorId, request.RecallIntervalMonths);
        }, cancellationToken);
    }

    /// <summary>Before approval the price is a proposal; after it a change needs a reason. Both are kept in the history.</summary>
    public Task<TreatmentPlanDto> ChangeItemPriceAsync(Guid planId, Guid itemId, ChangeTreatmentPlanItemPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(planId, (plan, items, now) =>
        {
            plan.EnsureNotClosed();
            var item = Find(items, itemId);
            if (!item.IsOpen)
            {
                throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The item is done or cancelled.");
            }

            var reason = plan.IsEditable
                ? Domain.Clinics.FieldRules.Optional("reason", request.Reason, TreatmentPlan.ReasonMaxLength)
                : Domain.Clinics.FieldRules.Required("reason", request.Reason, TreatmentPlan.ReasonMaxLength);
            var (oldPrice, oldDiscount) = (item.Price, item.Discount);
            item.SetPrice(request.Price, request.Discount);
            if (oldPrice != item.Price || oldDiscount != item.Discount)
            {
                History(plan, item.Id, TreatmentPlanChange.ItemPriceChanged, now, oldPrice, oldDiscount, item.Price, item.Discount, reason);
            }

            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<TreatmentPlanDto> CancelItemAsync(Guid planId, Guid itemId, TreatmentPlanReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(planId, (plan, items, now) =>
        {
            plan.EnsureNotClosed();
            var item = Find(items, itemId);
            var reason = item.Cancel(request.Reason);
            History(plan, item.Id, TreatmentPlanChange.ItemCancelled, now, reason: reason);
            Refresh(plan, items, now);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<TreatmentPlanDto> ReorderAsync(Guid planId, ReorderTreatmentPlanItemsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(planId, (plan, items, _) =>
        {
            plan.EnsureNotClosed();
            var ids = request.ItemIds ?? [];
            if (ids.Count != items.Count || ids.Distinct().Count() != ids.Count || ids.Any(id => items.All(i => i.Id != id)))
            {
                throw new DomainValidationException("itemIds", ValidationCodes.Invalid, "List every item of the plan once.");
            }

            for (var i = 0; i < ids.Count; i++)
            {
                Find(items, ids[i]).SetSequence(i + 1);
            }

            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>
    /// Books a visit for an item of an approved plan through the Booking Engine (all its checks and locks), then links it.
    /// A retry with the same Idempotency-Key gets the same visit. An item whose visit was cancelled can be booked again.
    /// </summary>
    public async Task<TreatmentPlanDto> BookItemAsync(Guid planId, Guid itemId, BookTreatmentPlanItemRequest request, string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = await db.TreatmentPlans.AsNoTracking().SingleOrDefaultAsync(p => p.Id == planId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        var item = await db.TreatmentPlanItems.AsNoTracking().SingleOrDefaultAsync(i => i.Id == itemId && i.PlanId == planId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        if (item.Status == TreatmentPlanItemStatus.Scheduled
            && await db.Appointments.AnyAsync(a => a.Id == item.AppointmentId && a.BranchId == request.BranchId && a.DoctorId == request.DoctorId
                && a.ChairId == request.ChairId && a.StartAtUtc == request.StartAtUtc && !RebookableAfter.Contains(a.Status), cancellationToken).ConfigureAwait(false))
        {
            return await GetAsync(planId, cancellationToken).ConfigureAwait(false); // a retry after a lost answer: already booked
        }

        await EnsureBookableAsync(plan, item, cancellationToken).ConfigureAwait(false);

        var appointment = await booking.CreateAsync(
            new CreateAppointmentRequest(request.BranchId, plan.PatientId, request.DoctorId, request.ChairId, request.StartAtUtc, [item.ServiceId],
                null, nameof(BookingSource.Reception), null, null),
            idempotencyKey, cancellationToken).ConfigureAwait(false);

        return await ChangeAsync(planId, async (p, items, now) =>
        {
            var current = Find(items, itemId);
            if (current.AppointmentId == appointment.Id)
            {
                return; // a retry: already linked
            }

            await EnsureBookableAsync(p, current, cancellationToken).ConfigureAwait(false);
            current.Schedule(appointment.Id);
            History(p, current.Id, TreatmentPlanChange.ItemScheduled, now);
            Refresh(p, items, now);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Called by <see cref="TreatmentService"/> inside its transaction: a procedure of a visit does an open item of an
    /// active plan of the same patient, with the same service and tooth.
    /// </summary>
    internal async Task CompleteItemAsync(Guid itemId, Procedure procedure, CancellationToken cancellationToken)
    {
        var item = await db.TreatmentPlanItems.SingleOrDefaultAsync(i => i.Id == itemId, cancellationToken).ConfigureAwait(false);
        if (item is null || item.PatientId != procedure.PatientId)
        {
            throw new DomainValidationException("treatmentPlanItemId", ValidationCodes.NotFound, "No such item in the patient's plans.");
        }

        var plan = await db.TreatmentPlans.SingleAsync(p => p.Id == item.PlanId, cancellationToken).ConfigureAwait(false);
        if (!plan.IsActive || !item.IsOpen)
        {
            throw new DomainValidationException("treatmentPlanItemId", ValidationCodes.InvalidTransition, "The plan is not approved, or the item is done or cancelled.");
        }

        if (item.ServiceId != procedure.ServiceId || item.Tooth != procedure.Tooth)
        {
            throw new DomainValidationException("treatmentPlanItemId", ValidationCodes.Invalid, "The procedure must have the item's service and tooth.");
        }

        item.Complete(procedure.Id, procedure.PerformedAtUtc);
        History(plan, item.Id, TreatmentPlanChange.ItemCompleted, procedure.PerformedAtUtc);
        var items = await db.TreatmentPlanItems.Where(i => i.PlanId == plan.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        Refresh(plan, items, procedure.PerformedAtUtc);
    }

    /// <summary>The procedure was voided: the item it did is to be done again.</summary>
    internal async Task ReopenItemAsync(Guid procedureId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var item = await db.TreatmentPlanItems.SingleOrDefaultAsync(i => i.ProcedureId == procedureId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return;
        }

        var plan = await db.TreatmentPlans.SingleAsync(p => p.Id == item.PlanId, cancellationToken).ConfigureAwait(false);
        item.Reopen();
        History(plan, item.Id, TreatmentPlanChange.ItemReopened, nowUtc);
        var items = await db.TreatmentPlanItems.Where(i => i.PlanId == plan.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        Refresh(plan, items, nowUtc);
    }

    private async Task<TreatmentPlanDto> GetAsync(Guid planId, CancellationToken cancellationToken)
    {
        var plan = await db.TreatmentPlans.AsNoTracking().SingleOrDefaultAsync(p => p.Id == planId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        return (await ToDtosAsync([plan], cancellationToken).ConfigureAwait(false))[0];
    }

    private async Task<TreatmentPlanDto> ChangeAsync(Guid planId, Func<TreatmentPlan, List<TreatmentPlanItem>, DateTimeOffset, Task> change,
        CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        await locks.RunLockedAsync([LockKeys.TreatmentPlan(tenantId, planId)], async ct =>
        {
            var plan = await db.TreatmentPlans.SingleOrDefaultAsync(p => p.Id == planId, ct).ConfigureAwait(false)
                ?? throw new NotFoundException();
            var items = await db.TreatmentPlanItems.Where(i => i.PlanId == planId).ToListAsync(ct).ConfigureAwait(false);
            await change(plan, items, clock.GetUtcNow()).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        return await GetAsync(planId, cancellationToken).ConfigureAwait(false);
    }

    private void Refresh(TreatmentPlan plan, IReadOnlyCollection<TreatmentPlanItem> items, DateTimeOffset now)
    {
        var before = plan.Status;
        if (plan.Refresh(items) is { } status)
        {
            History(plan, null, before == TreatmentPlanStatus.Completed ? TreatmentPlanChange.Reopened : TreatmentPlanChange.ForStatus(status), now);
        }
    }

    /// <summary>Rows of one change get times a tick apart, so the history keeps their order (ids do not sort by time in SQL Server).</summary>
    private void History(TreatmentPlan plan, Guid? itemId, string action, DateTimeOffset now, decimal? oldAmount = null, decimal? oldDiscount = null,
        decimal? newAmount = null, decimal? newDiscount = null, string? reason = null) =>
        db.TreatmentPlanChanges.Add(new TreatmentPlanChange(plan.TenantId, plan.Id, itemId, action, tenantContext.UserId, now.AddTicks(++_historyTicks),
            oldAmount, oldDiscount, newAmount, newDiscount, reason));

    private async Task EnsureBookableAsync(TreatmentPlan plan, TreatmentPlanItem item, CancellationToken cancellationToken)
    {
        if (!plan.IsActive)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "Items are booked once the plan is approved.");
        }

        if (!await IsBookableAsync(item, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The item is booked, done or cancelled.");
        }
    }

    private async Task<bool> IsBookableAsync(TreatmentPlanItem item, CancellationToken cancellationToken) =>
        item.Status == TreatmentPlanItemStatus.Planned
        || (item.Status == TreatmentPlanItemStatus.Scheduled
            && await db.Appointments.AnyAsync(a => a.Id == item.AppointmentId && RebookableAfter.Contains(a.Status), cancellationToken).ConfigureAwait(false));

    private async Task EnsureDoctorAsync(Guid? doctorId, CancellationToken cancellationToken)
    {
        if (doctorId is { } id && !(await DoctorsAsync(cancellationToken).ConfigureAwait(false)).ContainsKey(id))
        {
            throw new DomainValidationException("doctorId", ValidationCodes.NotDoctor, "Choose an active doctor of the clinic.");
        }
    }

    /// <summary>Active members with the Doctor role, by membership id.</summary>
    private async Task<Dictionary<Guid, string>> DoctorsAsync(CancellationToken cancellationToken) =>
        await (from m in db.Memberships.AsNoTracking()
               join u in db.Users.AsNoTracking() on m.UserId equals u.Id
               where m.Status == MembershipStatus.Active
                     && m.Roles.Any(mr => db.Roles.Any(r => r.Id == mr.RoleId && r.Code == RoleTemplates.Doctor))
               select new { m.Id, u.DisplayName })
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, cancellationToken).ConfigureAwait(false);

    private static TreatmentPlanItem Find(List<TreatmentPlanItem> items, Guid itemId) =>
        items.SingleOrDefault(i => i.Id == itemId) ?? throw new NotFoundException();

    private string ProtectTitle(string? title) =>
        protector.Protect(JsonSerializer.Serialize(new StoredTitle(Domain.Clinics.FieldRules.Required("title", title, TreatmentPlan.TitleMaxLength)), Json));

    private string? ProtectDescription(string? description) =>
        Domain.Clinics.FieldRules.Optional("description", description, TreatmentPlanItem.DescriptionMaxLength) is { } d ? protector.Protect(d) : null;

    private Guid RequireTenant() => tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");

    private async Task<List<TreatmentPlanDto>> ToDtosAsync(List<TreatmentPlan> plans, CancellationToken cancellationToken)
    {
        var planIds = plans.Select(p => p.Id).ToList();
        var items = await (from i in db.TreatmentPlanItems.AsNoTracking()
                           join s in db.Services.AsNoTracking() on i.ServiceId equals s.Id
                           where planIds.Contains(i.PlanId)
                           select new { i, s.Name })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var appointmentIds = items.Where(x => x.i.AppointmentId != null).Select(x => x.i.AppointmentId!.Value).Distinct().ToList();
        var appointments = await db.Appointments.AsNoTracking().Where(a => appointmentIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, cancellationToken).ConfigureAwait(false);
        var procedureIds = items.Where(x => x.i.ProcedureId != null).Select(x => x.i.ProcedureId!.Value).ToList();
        var encounters = await db.Procedures.AsNoTracking().Where(p => procedureIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.EncounterId, cancellationToken).ConfigureAwait(false);
        var changes = await db.TreatmentPlanChanges.AsNoTracking().Where(c => planIds.Contains(c.PlanId))
            .OrderBy(c => c.AtUtc).ToListAsync(cancellationToken).ConfigureAwait(false);
        var doctorIds = items.Where(x => x.i.DoctorId != null).Select(x => x.i.DoctorId!.Value).Distinct().ToList();
        var doctors = await (from m in db.Memberships.AsNoTracking()
                             join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                             where doctorIds.Contains(m.Id)
                             select new { m.Id, u.DisplayName })
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, cancellationToken).ConfigureAwait(false);
        var userIds = plans.SelectMany(p => new[] { p.CreatedByUserId, p.ApprovedByUserId }).Concat(changes.Select(c => c.UserId))
            .Where(u => u is not null).Select(u => u!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        string? Name(Guid? id) => id is { } v && names.TryGetValue(v, out var n) ? n : null;

        var result = new List<TreatmentPlanDto>();
        foreach (var plan in plans)
        {
            var planItems = items.Where(x => x.i.PlanId == plan.Id).OrderBy(x => x.i.Sequence).ToList();
            var dtos = planItems.Select(x =>
            {
                var i = x.i;
                var appointment = i.AppointmentId is { } aid && appointments.TryGetValue(aid, out var a) ? a : null;
                var bookable = plan.IsActive && (i.Status == TreatmentPlanItemStatus.Planned
                    || (i.Status == TreatmentPlanItemStatus.Scheduled && appointment is not null && RebookableAfter.Contains(appointment.Status)));
                List<string> actions = [];
                if (!plan.IsClosed && i.Status != TreatmentPlanItemStatus.Cancelled)
                {
                    actions.Add(TreatmentPlanActions.Edit);
                }

                if (!plan.IsClosed && i.IsOpen)
                {
                    actions.AddRange([TreatmentPlanActions.ChangePrice, TreatmentPlanActions.Cancel]);
                }

                if (bookable)
                {
                    actions.Add(TreatmentPlanActions.Book);
                }

                if (plan.IsActive && i.IsOpen)
                {
                    actions.Add(TreatmentPlanActions.Complete);
                }

                return new TreatmentPlanItemDto(i.Id, i.Sequence, i.ServiceId, x.Name, i.Tooth, i.SurfaceList,
                    i.ProtectedDescription is { } d ? protector.Unprotect(d) : null,
                    i.Price, i.Discount, i.Total, ServicePrice.Currency, i.DoctorId,
                    i.DoctorId is { } did && doctors.TryGetValue(did, out var dn) ? dn : null,
                    i.RecallIntervalMonths, i.Status.ToString(), i.AppointmentId, appointment?.StartAtUtc, appointment?.Status.ToString(),
                    i.ProcedureId, i.ProcedureId is { } pid && encounters.TryGetValue(pid, out var eid) ? eid : null,
                    i.CompletedAtUtc, i.CancelReason, actions);
            }).ToList();
            var title = JsonSerializer.Deserialize<StoredTitle>(protector.Unprotect(plan.ProtectedContent), Json)?.Title ?? string.Empty;
            var active = planItems.Where(x => x.i.Status != TreatmentPlanItemStatus.Cancelled).ToList();
            result.Add(new TreatmentPlanDto(plan.Id, plan.PatientId, title, plan.Status.ToString(), plan.BranchId, Name(plan.CreatedByUserId),
                plan.CreatedAtUtc, Name(plan.ApprovedByUserId), plan.ApprovedAtUtc, plan.CancelReason,
                active.Sum(x => x.i.Total), active.Where(x => x.i.Status == TreatmentPlanItemStatus.Completed).Sum(x => x.i.Total), ServicePrice.Currency,
                dtos,
                [.. changes.Where(c => c.PlanId == plan.Id).Select(c => new TreatmentPlanChangeDto(c.Id, c.ItemId, c.Action, Name(c.UserId), c.AtUtc,
                    c.OldAmount, c.OldDiscount, c.NewAmount, c.NewDiscount, c.Reason))],
                plan.AllowedActions()));
        }

        return result;
    }

    /// <summary>The stored shape (encrypted as a whole); new fields must be optional so old rows still read.</summary>
    private sealed record StoredTitle(string Title);
}
