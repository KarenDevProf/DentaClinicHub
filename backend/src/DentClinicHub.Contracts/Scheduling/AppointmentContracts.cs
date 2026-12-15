namespace DentClinicHub.Contracts.Scheduling;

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
    DateTimeOffset CreatedAtUtc);

/// <summary>What the booking form of a branch offers: active doctors working there, active chairs, active services.</summary>
public sealed record BookingOptionsResponse(
    IReadOnlyList<BookingDoctorDto> Doctors,
    IReadOnlyList<BookingChairDto> Chairs,
    IReadOnlyList<BookingServiceDto> Services);

public sealed record BookingDoctorDto(Guid DoctorId, string Name);

public sealed record BookingChairDto(Guid ChairId, string Name, string RoomName);

/// <param name="DoctorIds">Doctors who provide the service; empty means any doctor.</param>
public sealed record BookingServiceDto(Guid ServiceId, string Name, int DurationMinutes, IReadOnlyList<Guid> DoctorIds);
