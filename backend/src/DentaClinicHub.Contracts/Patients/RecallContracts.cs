namespace DentaClinicHub.Contracts.Patients;

/// <summary>One "time to invite" item (task 3.9): a completed service with a recall rule, for one patient.</summary>
/// <param name="Status">Open, Contacted, Postponed or Declined.</param>
/// <param name="DueAtUtc">Last visit + the service's recall interval.</param>
/// <param name="LastContactBy">Who set the last mark.</param>
public sealed record RecallItemResponse(
    Guid Id,
    Guid PatientId,
    int PatientNumber,
    string PatientName,
    string? Phone,
    Guid ServiceId,
    string ServiceName,
    DateTimeOffset LastVisitAtUtc,
    DateTimeOffset DueAtUtc,
    string Status,
    DateTimeOffset? PostponedUntilUtc,
    DateTimeOffset? LastContactAtUtc,
    string? LastContactBy,
    string? Note);

/// <param name="Total">All items of this view; at most 200 are returned, oldest due first.</param>
public sealed record RecallListResponse(IReadOnlyList<RecallItemResponse> Items, int Total);

/// <param name="Note">Optional, up to 500 characters: what was agreed. No clinical details.</param>
public sealed record RecallMarkRequest(string? Note);

/// <param name="Until">Local date in the clinic's time zone when the patient is back on the list.</param>
public sealed record PostponeRecallRequest(DateOnly Until, string? Note);
