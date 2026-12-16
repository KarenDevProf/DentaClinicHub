using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinical;

public enum TreatmentPlanStatus
{
    Draft = 0,
    Proposed = 1,
    Approved = 2,
    InProgress = 3,
    Completed = 4,
    Cancelled = 5,
}

public enum TreatmentPlanItemStatus
{
    Planned = 0,
    Scheduled = 1,
    Completed = 2,
    Cancelled = 3,
}

/// <summary>Steps of a plan and its items, as the API offers them (permissions are checked separately).</summary>
public static class TreatmentPlanActions
{
    public const string Propose = "propose";
    public const string ReturnToDraft = "returnToDraft";
    public const string Approve = "approve";
    public const string Cancel = "cancel";
    public const string AddItem = "addItem";
    public const string Reorder = "reorder";
    public const string Edit = "edit";
    public const string ChangePrice = "changePrice";
    public const string Book = "book";
    public const string Complete = "complete";
}

/// <summary>
/// A treatment plan of a patient (task 4.5, spec 15): items over several teeth, visits and doctors with prices from the
/// price list. Draft → Proposed → Approved → InProgress → Completed, or Cancelled. Approval records that the patient
/// agreed to the plan and its cost; it says nothing about a medical result. InProgress and Completed follow the items.
/// </summary>
public sealed class TreatmentPlan : Entity, ITenantOwned, IAuditable
{
    public const int TitleMaxLength = 200;
    public const int ReasonMaxLength = 500;
    public const int MaxItems = 100;

    private TreatmentPlan()
    {
        ProtectedContent = string.Empty;
    }

    public TreatmentPlan(Guid tenantId, Guid patientId, Guid? branchId, string protectedContent, Guid? userId, DateTimeOffset nowUtc)
    {
        ArgumentException.ThrowIfNullOrEmpty(protectedContent);
        TenantId = tenantId;
        PatientId = patientId;
        BranchId = branchId;
        ProtectedContent = protectedContent;
        Status = TreatmentPlanStatus.Draft;
        CreatedByUserId = userId;
        CreatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>Prices come from this branch's price list if set, otherwise from the clinic's.</summary>
    public Guid? BranchId { get; private set; }

    /// <summary>The title as encrypted JSON (it may name a diagnosis; medical data, ADR 0023).</summary>
    public string ProtectedContent { get; private set; }

    public TreatmentPlanStatus Status { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public Guid? ApprovedByUserId { get; private set; }

    public string? CancelReason { get; private set; }

    /// <summary>Items can be added and prices changed freely only before approval.</summary>
    public bool IsEditable => Status is TreatmentPlanStatus.Draft or TreatmentPlanStatus.Proposed;

    /// <summary>Approved and not finished: items can be booked and done.</summary>
    public bool IsActive => Status is TreatmentPlanStatus.Approved or TreatmentPlanStatus.InProgress;

    public bool IsClosed => Status is TreatmentPlanStatus.Completed or TreatmentPlanStatus.Cancelled;

    public void SetContent(string protectedContent)
    {
        ArgumentException.ThrowIfNullOrEmpty(protectedContent);
        EnsureNotClosed();
        ProtectedContent = protectedContent;
    }

    public void Propose(IEnumerable<TreatmentPlanItem> items)
    {
        Require(TreatmentPlanStatus.Draft);
        if (!items.Any(i => i.Status != TreatmentPlanItemStatus.Cancelled))
        {
            throw new DomainValidationException("items", ValidationCodes.Required, "Add at least one item.");
        }

        Status = TreatmentPlanStatus.Proposed;
    }

    public void ReturnToDraft()
    {
        Require(TreatmentPlanStatus.Proposed);
        Status = TreatmentPlanStatus.Draft;
    }

    public void Approve(Guid? userId, DateTimeOffset nowUtc)
    {
        Require(TreatmentPlanStatus.Proposed);
        Status = TreatmentPlanStatus.Approved;
        ApprovedByUserId = userId;
        ApprovedAtUtc = nowUtc;
    }

    public string Cancel(string? reason)
    {
        EnsureNotClosed();
        CancelReason = Clinics.FieldRules.Required("reason", reason, ReasonMaxLength);
        Status = TreatmentPlanStatus.Cancelled;
        return CancelReason;
    }

    /// <summary>
    /// Moves an approved plan along with its items: started once an item is booked or done, completed once every item
    /// left is done, and back in progress if a done item is reopened. Returns the new status if it changed.
    /// </summary>
    public TreatmentPlanStatus? Refresh(IReadOnlyCollection<TreatmentPlanItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (!IsActive && Status != TreatmentPlanStatus.Completed)
        {
            return null;
        }

        var left = items.Where(i => i.Status != TreatmentPlanItemStatus.Cancelled).ToList();
        var next = left.Count > 0 && left.All(i => i.Status == TreatmentPlanItemStatus.Completed)
            ? TreatmentPlanStatus.Completed
            : left.Any(i => i.Status is TreatmentPlanItemStatus.Scheduled or TreatmentPlanItemStatus.Completed)
                ? TreatmentPlanStatus.InProgress
                : Status == TreatmentPlanStatus.Completed ? TreatmentPlanStatus.InProgress : Status;
        if (next == Status)
        {
            return null;
        }

        Status = next;
        return next;
    }

    public IReadOnlyList<string> AllowedActions() => Status switch
    {
        TreatmentPlanStatus.Draft => [TreatmentPlanActions.Propose, TreatmentPlanActions.AddItem, TreatmentPlanActions.Reorder, TreatmentPlanActions.Cancel],
        TreatmentPlanStatus.Proposed =>
        [
            TreatmentPlanActions.Approve, TreatmentPlanActions.ReturnToDraft, TreatmentPlanActions.AddItem, TreatmentPlanActions.Reorder,
            TreatmentPlanActions.Cancel,
        ],
        TreatmentPlanStatus.Approved or TreatmentPlanStatus.InProgress => [TreatmentPlanActions.Reorder, TreatmentPlanActions.Cancel],
        _ => [],
    };

    public void EnsureEditable()
    {
        if (!IsEditable)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "Items are added only before approval; start a new plan.");
        }
    }

    public void EnsureNotClosed()
    {
        if (IsClosed)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The plan is closed.");
        }
    }

    private void Require(TreatmentPlanStatus status)
    {
        if (Status != status)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, $"Allowed only from {status}.");
        }
    }
}

/// <summary>
/// One step of a plan (task 4.5): a service of the price list, optionally on a tooth and surfaces, with its price in AMD
/// taken from the price list when added, a discount, an order, a doctor and its own status. Booked through the Booking
/// Engine, done when a procedure of a visit is recorded for it. An item with a recall interval puts the patient on the
/// "time to invite" list that many months after the visit where it was done (v2.1 §4).
/// </summary>
public sealed class TreatmentPlanItem : Entity, ITenantOwned, IAuditable
{
    public const int DescriptionMaxLength = 1000;

    private TreatmentPlanItem()
    {
        Surfaces = string.Empty;
    }

    public TreatmentPlanItem(Guid tenantId, TreatmentPlan plan, Guid serviceId, int? tooth, IEnumerable<string>? surfaces, decimal price, int sequence)
    {
        ArgumentNullException.ThrowIfNull(plan);
        TenantId = tenantId;
        PlanId = plan.Id;
        PatientId = plan.PatientId;
        ServiceId = serviceId;
        Tooth = tooth;
        Surfaces = string.Join(',', Fdi.CheckSurfaces(tooth, surfaces));
        Sequence = sequence;
        Status = TreatmentPlanItemStatus.Planned;
        SetPrice(price, 0);
    }

    public Guid TenantId { get; private set; }

    public Guid PlanId { get; private set; }

    public Guid PatientId { get; private set; }

    public Guid ServiceId { get; private set; }

    public int? Tooth { get; private set; }

    /// <summary>Comma-separated, in the tooth's surface order; empty = the whole tooth or no tooth.</summary>
    public string Surfaces { get; private set; }

    public IReadOnlyList<string> SurfaceList => Surfaces.Length == 0 ? [] : Surfaces.Split(',');

    /// <summary>Optional description, encrypted (medical data).</summary>
    public string? ProtectedDescription { get; private set; }

    /// <summary>Whole drams (AMD), from the price list when the item was added; changes are kept in the history.</summary>
    public decimal Price { get; private set; }

    /// <summary>Whole drams, at most the price.</summary>
    public decimal Discount { get; private set; }

    public decimal Total => Price - Discount;

    /// <summary>1-based order of the items in the plan.</summary>
    public int Sequence { get; private set; }

    /// <summary>The doctor (membership) who should do it, if chosen.</summary>
    public Guid? DoctorId { get; private set; }

    /// <summary>Invite the patient again this many months after the item was done (1–60), if set.</summary>
    public int? RecallIntervalMonths { get; private set; }

    public TreatmentPlanItemStatus Status { get; private set; }

    /// <summary>The latest visit booked for this item.</summary>
    public Guid? AppointmentId { get; private set; }

    /// <summary>The procedure that did this item.</summary>
    public Guid? ProcedureId { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public string? CancelReason { get; private set; }

    public bool IsOpen => Status is TreatmentPlanItemStatus.Planned or TreatmentPlanItemStatus.Scheduled;

    public void SetPrice(decimal price, decimal discount)
    {
        if (price < 0 || price > ServicePrice.MaxAmount || decimal.Truncate(price) != price)
        {
            throw new DomainValidationException("price", ValidationCodes.Invalid, "Price must be whole drams from 0 to 100 000 000.");
        }

        if (discount < 0 || discount > price || decimal.Truncate(discount) != discount)
        {
            throw new DomainValidationException("discount", ValidationCodes.Invalid, "Discount must be whole drams from 0 to the price.");
        }

        Price = price;
        Discount = discount;
    }

    public void SetDetails(string? protectedDescription, Guid? doctorId, int? recallIntervalMonths)
    {
        if (Status == TreatmentPlanItemStatus.Cancelled)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The item is cancelled.");
        }

        ProtectedDescription = protectedDescription;
        DoctorId = doctorId;
        RecallIntervalMonths = recallIntervalMonths is { } m ? Patients.PatientRecall.ValidateInterval(m) : null;
    }

    public void SetSequence(int sequence) => Sequence = sequence;

    public void Schedule(Guid appointmentId)
    {
        RequireOpen();
        AppointmentId = appointmentId;
        Status = TreatmentPlanItemStatus.Scheduled;
    }

    public void Complete(Guid procedureId, DateTimeOffset nowUtc)
    {
        RequireOpen();
        ProcedureId = procedureId;
        CompletedAtUtc = nowUtc;
        Status = TreatmentPlanItemStatus.Completed;
    }

    /// <summary>The procedure that did the item was voided: the item is to be done again.</summary>
    public void Reopen()
    {
        if (Status != TreatmentPlanItemStatus.Completed)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The item is not done.");
        }

        ProcedureId = null;
        CompletedAtUtc = null;
        Status = AppointmentId is null ? TreatmentPlanItemStatus.Planned : TreatmentPlanItemStatus.Scheduled;
    }

    public string Cancel(string? reason)
    {
        RequireOpen();
        CancelReason = Clinics.FieldRules.Required("reason", reason, TreatmentPlan.ReasonMaxLength);
        Status = TreatmentPlanItemStatus.Cancelled;
        return CancelReason;
    }

    private void RequireOpen()
    {
        if (!IsOpen)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The item is done or cancelled.");
        }
    }
}

/// <summary>
/// Append-only history of a plan (task 4.5): status steps, approval, items added or cancelled, price changes with the
/// old and new amounts, bookings and done items. Holds amounts and reasons, no clinical text.
/// </summary>
public sealed class TreatmentPlanChange : Entity, ITenantOwned
{
    public const string Created = "created";
    public const string Proposed = "proposed";
    public const string ReturnedToDraft = "returnedToDraft";
    public const string Approved = "approved";
    public const string Started = "started";
    public const string Completed = "completed";
    public const string Reopened = "reopened";
    public const string Cancelled = "cancelled";
    public const string ItemAdded = "itemAdded";
    public const string ItemPriceChanged = "itemPriceChanged";
    public const string ItemScheduled = "itemScheduled";
    public const string ItemCompleted = "itemCompleted";
    public const string ItemReopened = "itemReopened";
    public const string ItemCancelled = "itemCancelled";

    private TreatmentPlanChange()
    {
        Action = string.Empty;
    }

    public TreatmentPlanChange(Guid tenantId, Guid planId, Guid? itemId, string action, Guid? userId, DateTimeOffset atUtc,
        decimal? oldAmount = null, decimal? oldDiscount = null, decimal? newAmount = null, decimal? newDiscount = null, string? reason = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(action);
        TenantId = tenantId;
        PlanId = planId;
        ItemId = itemId;
        Action = action;
        UserId = userId;
        AtUtc = atUtc;
        OldAmount = oldAmount;
        OldDiscount = oldDiscount;
        NewAmount = newAmount;
        NewDiscount = newDiscount;
        Reason = reason;
    }

    public Guid TenantId { get; private set; }

    public Guid PlanId { get; private set; }

    public Guid? ItemId { get; private set; }

    public string Action { get; private set; }

    public Guid? UserId { get; private set; }

    public DateTimeOffset AtUtc { get; private set; }

    /// <summary>An item's price before a change.</summary>
    public decimal? OldAmount { get; private set; }

    public decimal? OldDiscount { get; private set; }

    /// <summary>An item's new price, or the plan's total when it was approved.</summary>
    public decimal? NewAmount { get; private set; }

    public decimal? NewDiscount { get; private set; }

    /// <summary>Why: a cancellation, a price change after approval, or how the patient agreed.</summary>
    public string? Reason { get; private set; }

    /// <summary>Status changes that <see cref="TreatmentPlan.Refresh"/> makes, as history actions.</summary>
    public static string ForStatus(TreatmentPlanStatus status) => status switch
    {
        TreatmentPlanStatus.InProgress => Started,
        TreatmentPlanStatus.Completed => Completed,
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}
