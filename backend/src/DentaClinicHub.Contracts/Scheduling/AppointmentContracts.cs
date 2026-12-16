namespace DentaClinicHub.Contracts.Scheduling;

/// <summary>A new visit booked by the clinic. The end is computed from the services (doctor's duration first) unless <paramref name="DurationMinutes"/> is given.</summary>
/// <param name="DoctorId">The doctor's membership id in this clinic.</param>
/// <param name="StartAtUtc">UTC, on a 5-minute step.</param>
/// <param name="DurationMinutes">Overrides the computed length; required when no service is chosen.</param>
/// <param name="Source">Reception, Phone or WalkIn.</param>
public sealed record CreateAppointmentRequest(
    Guid BranchId,
    Guid PatientId,
    Guid DoctorId,
    Guid ChairId,
    DateTimeOffset StartAtUtc,
    IReadOnlyList<Guid>? ServiceIds,
    int? DurationMinutes,
    string? Source,
    string? Reason,
    string? Notes);

public sealed record AppointmentServiceDto(Guid ServiceId, string Name, int DurationMinutes);

/// <param name="Status">Scheduled, Confirmed, Arrived, InProgress, Completed, Cancelled or NoShow.</param>
/// <param name="EncounterId">The doctor's visit record once the visit was started (task 4.2); its content needs MedicalRecords.Read.</param>
/// <param name="AllowedActions">Steps the state machine allows now (confirm, arrive, start, complete, no-show, cancel, reschedule); permissions are checked separately.</param>
public sealed record AppointmentResponse(
    Guid Id,
    Guid BranchId,
    string BranchName,
    Guid? PatientId,
    int? PatientNumber,
    string? PatientName,
    Guid DoctorId,
    string DoctorName,
    Guid ChairId,
    string ChairName,
    DateTimeOffset StartAtUtc,
    DateTimeOffset EndAtUtc,
    string Status,
    string Source,
    string? Reason,
    string? Notes,
    IReadOnlyList<AppointmentServiceDto> Services,
    DateTimeOffset CreatedAtUtc,
    string? CancelReason,
    IReadOnlyList<string> AllowedActions,
    Guid? EncounterId);

/// <summary>What the booking form of a branch offers: active doctors working there, active chairs, active services.</summary>
public sealed record BookingOptionsResponse(
    IReadOnlyList<BookingDoctorDto> Doctors,
    IReadOnlyList<BookingChairDto> Chairs,
    IReadOnlyList<BookingServiceDto> Services);

public sealed record BookingDoctorDto(Guid DoctorId, string Name);

public sealed record BookingChairDto(Guid ChairId, string Name, string RoomName);

/// <param name="DoctorIds">Doctors who provide the service; empty means any doctor.</param>
public sealed record BookingServiceDto(Guid ServiceId, string Name, int DurationMinutes, IReadOnlyList<Guid> DoctorIds);

/// <summary>Move a visit in its branch. Doctor and chair stay unless given; the length stays unless given.</summary>
public sealed record RescheduleAppointmentRequest(DateTimeOffset StartAtUtc, Guid? DoctorId, Guid? ChairId, int? DurationMinutes);

/// <param name="Reason">Required.</param>
public sealed record CancelAppointmentRequest(string Reason);

/// <summary>One step of the status history: from → to, with who and when.</summary>
public sealed record AppointmentStatusChangeDto(string? FromStatus, string ToStatus, string? Reason, string? ChangedBy, DateTimeOffset ChangedAtUtc);

/// <param name="Color">The doctor's calendar colour from the profile (#RRGGBB), if set.</param>
public sealed record CalendarDoctorDto(Guid DoctorId, string Name, string? Color);

/// <summary>A UTC interval [start, end).</summary>
public sealed record TimeIntervalDto(DateTimeOffset StartAtUtc, DateTimeOffset EndAtUtc);

public sealed record DoctorIntervalDto(Guid DoctorId, DateTimeOffset StartAtUtc, DateTimeOffset EndAtUtc);

/// <param name="Kind">Vacation, SickLeave, ExternalBusy, Training or Other.</param>
public sealed record DoctorAbsenceDto(Guid DoctorId, DateTimeOffset StartAtUtc, DateTimeOffset EndAtUtc, string Kind);

public sealed record ClosedDayDto(DateOnly Date, string Name);

/// <summary>
/// Everything the calendar grid of a branch needs besides the visits, for local dates [from, to]. Weekly opening hours
/// and shifts are already turned into UTC intervals of those dates (closed days left out), so the browser does no
/// schedule arithmetic.
/// </summary>
public sealed record CalendarResponse(
    string TimeZoneId,
    IReadOnlyList<BookingChairDto> Chairs,
    IReadOnlyList<CalendarDoctorDto> Doctors,
    IReadOnlyList<TimeIntervalDto> OpenHours,
    IReadOnlyList<DoctorIntervalDto> DoctorHours,
    IReadOnlyList<DoctorAbsenceDto> Absences,
    IReadOnlyList<ClosedDayDto> ClosedDays);

/// <summary>A start time where the doctor and a chair are free for the whole visit (task 3.7). Not a hold.</summary>
public sealed record FreeSlotDto(DateTimeOffset StartAtUtc, DateTimeOffset EndAtUtc, Guid DoctorId, string DoctorName, Guid ChairId, string ChairName);

public sealed record FreeSlotsResponse(IReadOnlyList<FreeSlotDto> Slots);

/// <summary>
/// The same visit repeated every <paramref name="IntervalWeeks"/> weeks at the same clinic time, <paramref name="Count"/>
/// visits including the first. Each visit goes through the booking engine on its own.
/// </summary>
public sealed record CreateAppointmentSeriesRequest(
    Guid BranchId,
    Guid PatientId,
    Guid DoctorId,
    Guid ChairId,
    DateTimeOffset FirstStartAtUtc,
    IReadOnlyList<Guid>? ServiceIds,
    int? DurationMinutes,
    string? Source,
    string? Reason,
    string? Notes,
    int IntervalWeeks,
    int Count);

/// <param name="Reason">A SLOT_UNAVAILABLE reason (doctorBusy, closedDay…) or a validation code such as inPast.</param>
public sealed record SeriesSkippedDto(DateTimeOffset StartAtUtc, string Reason);

public sealed record AppointmentSeriesResponse(IReadOnlyList<AppointmentResponse> Created, IReadOnlyList<SeriesSkippedDto> Skipped);
