namespace DentaClinicHub.Contracts.Clinical;

/// <param name="BranchId">Prices of this branch's price list; empty = the clinic's prices.</param>
public sealed record CreateTreatmentPlanRequest(string Title, Guid? BranchId);

public sealed record RenameTreatmentPlanRequest(string Title);

/// <param name="Note">How the patient agreed (e.g. signed on paper); optional, kept in the history.</param>
public sealed record ApproveTreatmentPlanRequest(string? Note);

/// <param name="Reason">Required: why the plan or item is cancelled, or (after approval) why the price changed.</param>
public sealed record TreatmentPlanReasonRequest(string Reason);

/// <param name="Surfaces">Surfaces of the tooth; empty = the whole tooth.</param>
/// <param name="DoctorId">The doctor (membership id) who should do it; optional.</param>
/// <param name="Discount">Whole drams, at most the price; the price itself comes from the price list.</param>
/// <param name="RecallIntervalMonths">Invite the patient again this many months (1–60) after the item was done.</param>
public sealed record AddTreatmentPlanItemRequest(
    Guid ServiceId,
    int? Tooth,
    IReadOnlyList<string>? Surfaces,
    string? Description,
    Guid? DoctorId,
    decimal? Discount,
    int? RecallIntervalMonths);

public sealed record UpdateTreatmentPlanItemRequest(string? Description, Guid? DoctorId, int? RecallIntervalMonths);

/// <param name="Reason">Required once the plan is approved.</param>
public sealed record ChangeTreatmentPlanItemPriceRequest(decimal Price, decimal Discount, string? Reason);

/// <param name="ItemIds">All items of the plan in the new order.</param>
public sealed record ReorderTreatmentPlanItemsRequest(IReadOnlyList<Guid> ItemIds);

/// <summary>Books a visit for a plan item through the Booking Engine: the item's service, the patient of the plan.</summary>
public sealed record BookTreatmentPlanItemRequest(Guid BranchId, Guid DoctorId, Guid ChairId, DateTimeOffset StartAtUtc);

/// <param name="Status">Planned, Scheduled, Completed or Cancelled.</param>
/// <param name="Total">Price minus discount, AMD.</param>
/// <param name="AppointmentStatus">Status of the booked visit, if any.</param>
/// <param name="AllowedActions">edit, changePrice, cancel, book, complete — what the plan and item allow now.</param>
public sealed record TreatmentPlanItemDto(
    Guid Id,
    int Sequence,
    Guid ServiceId,
    string ServiceName,
    int? Tooth,
    IReadOnlyList<string> Surfaces,
    string? Description,
    decimal Price,
    decimal Discount,
    decimal Total,
    string Currency,
    Guid? DoctorId,
    string? DoctorName,
    int? RecallIntervalMonths,
    string Status,
    Guid? AppointmentId,
    DateTimeOffset? AppointmentStartAtUtc,
    string? AppointmentStatus,
    Guid? ProcedureId,
    Guid? EncounterId,
    DateTimeOffset? CompletedAtUtc,
    string? CancelReason,
    IReadOnlyList<string> AllowedActions);

/// <param name="Action">created, proposed, returnedToDraft, approved, started, completed, reopened, cancelled, itemAdded,
/// itemPriceChanged, itemScheduled, itemCompleted, itemReopened or itemCancelled.</param>
/// <param name="NewAmount">An item's new price, or the plan's total on approval.</param>
public sealed record TreatmentPlanChangeDto(
    Guid Id,
    Guid? ItemId,
    string Action,
    string? UserName,
    DateTimeOffset AtUtc,
    decimal? OldAmount,
    decimal? OldDiscount,
    decimal? NewAmount,
    decimal? NewDiscount,
    string? Reason);

/// <param name="Status">Draft, Proposed, Approved, InProgress, Completed or Cancelled.</param>
/// <param name="Total">Sum of the items that are not cancelled, after discounts, AMD.</param>
/// <param name="AllowedActions">propose, returnToDraft, approve, cancel, addItem, reorder.</param>
public sealed record TreatmentPlanDto(
    Guid Id,
    Guid PatientId,
    string Title,
    string Status,
    Guid? BranchId,
    string? CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? CancelReason,
    decimal Total,
    decimal CompletedTotal,
    string Currency,
    IReadOnlyList<TreatmentPlanItemDto> Items,
    IReadOnlyList<TreatmentPlanChangeDto> History,
    IReadOnlyList<string> AllowedActions);

public sealed record TreatmentPlanListResponse(IReadOnlyList<TreatmentPlanDto> Plans);

/// <summary>What the plan form offers: active services with the clinic's current price, and the clinic's doctors.</summary>
public sealed record TreatmentPlanOptionsResponse(IReadOnlyList<TreatmentPlanServiceOption> Services, IReadOnlyList<TreatmentPlanDoctorOption> Doctors);

/// <param name="Price">Current clinic price in AMD; null = no price set yet (the item cannot be added).</param>
public sealed record TreatmentPlanServiceOption(Guid ServiceId, string Name, decimal? Price, int? RecallIntervalMonths);

public sealed record TreatmentPlanDoctorOption(Guid DoctorId, string Name);

