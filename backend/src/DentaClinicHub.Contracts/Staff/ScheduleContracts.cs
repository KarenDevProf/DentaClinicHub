namespace DentaClinicHub.Contracts.Staff;

/// <summary>A weekly work period in the branch's local time, [start, end). Day: ISO 8601, 1 = Monday … 7 = Sunday.</summary>
public sealed record DoctorShiftDto(Guid BranchId, int Day, TimeOnly Start, TimeOnly End);

public sealed record DoctorScheduleResponse(IReadOnlyList<DoctorShiftDto> Shifts);

/// <summary>The whole new week; an empty list clears it.</summary>
public sealed record SaveDoctorScheduleRequest(IReadOnlyList<DoctorShiftDto>? Shifts);

/// <param name="Kind">Vacation, SickLeave, ExternalBusy, Training or Other.</param>
/// <param name="StartLocal">Start in the clinic's time zone (<paramref name="TimeZoneId"/>), shown to people.</param>
public sealed record ScheduleExceptionResponse(
    Guid Id,
    string Kind,
    DateTimeOffset StartAtUtc,
    DateTimeOffset EndAtUtc,
    DateTime StartLocal,
    DateTime EndLocal,
    string TimeZoneId,
    string? Note);

/// <summary>Start and end as wall-clock time in the clinic's time zone; the server converts them to UTC. [start, end).</summary>
/// <param name="Note">Not allowed for ExternalBusy (no details about another clinic).</param>
public sealed record CreateScheduleExceptionRequest(string Kind, DateTime StartLocal, DateTime EndLocal, string? Note);
