using DentClinicHub.Domain.Clinics;
using DentClinicHub.SharedKernel;

namespace DentClinicHub.Domain.Scheduling;

/// <summary>
/// A visit in the clinic calendar (spec sections 09, 13; v2.1 §3.1). Time is UTC and half-open [start, end).
/// Created only by the booking service, which locks the doctor and the chair and re-checks availability in the same
/// transaction. Status changes (confirm, arrive, cancel…) come with task 3.4.
/// </summary>
public sealed class Appointment : Entity, ITenantOwned, IAuditable
{
    public const int ReasonMaxLength = 200;
    public const int NotesMaxLength = 1000;
    public const int MaxServices = 10;
    public static readonly TimeSpan MaxLength = TimeSpan.FromHours(12);

    /// <summary>Statuses that keep the doctor and the chair busy. Cancelled and NoShow free the time.</summary>
    public static readonly IReadOnlyList<AppointmentStatus> BlockingStatuses =
    [
        AppointmentStatus.Scheduled, AppointmentStatus.Confirmed, AppointmentStatus.Arrived, AppointmentStatus.InProgress, AppointmentStatus.Completed,
    ];

    private readonly List<AppointmentServiceItem> _services = [];

    private Appointment()
    {
    }

    public Appointment(Guid tenantId, AppointmentSlot slot, Guid patientId, BookingSource source, string? reason, string? notes, Guid? userId, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (!Enum.IsDefined(source))
        {
            throw new DomainValidationException("source", ValidationCodes.Invalid, "Unknown booking source.");
        }

        Validate(slot.StartAtUtc, slot.EndAtUtc);
        TenantId = tenantId;
        BranchId = slot.BranchId;
        DoctorId = slot.DoctorId;
        ChairId = slot.ChairId;
        StartAtUtc = slot.StartAtUtc;
        EndAtUtc = slot.EndAtUtc;
        PatientId = patientId;
        Source = source;
        Reason = FieldRules.Optional("reason", reason, ReasonMaxLength);
        Notes = FieldRules.Optional("notes", notes, NotesMaxLength);
        Status = AppointmentStatus.Scheduled;
        CreatedByUserId = userId;
        CreatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>Null only for a Marketplace booking of a person without a card (v2.1 §3.2, phase 7).</summary>
    public Guid? PatientId { get; private set; }

    /// <summary>The doctor's membership in this clinic.</summary>
    public Guid DoctorId { get; private set; }

    public Guid ChairId { get; private set; }

    public DateTimeOffset StartAtUtc { get; private set; }

    public DateTimeOffset EndAtUtc { get; private set; }

    public AppointmentStatus Status { get; private set; }

    public BookingSource Source { get; private set; }

    public string? Reason { get; private set; }

    public string? Notes { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<AppointmentServiceItem> Services => _services;

    /// <summary>[start, end) overlaps [otherStart, otherEnd).</summary>
    public static bool Overlaps(DateTimeOffset start, DateTimeOffset end, DateTimeOffset otherStart, DateTimeOffset otherEnd) =>
        start < otherEnd && end > otherStart;

    public static void Validate(DateTimeOffset startAtUtc, DateTimeOffset endAtUtc)
    {
        if (startAtUtc.Offset != TimeSpan.Zero || endAtUtc.Offset != TimeSpan.Zero)
        {
            throw new DomainValidationException("startAtUtc", ValidationCodes.Invalid, "Times must be UTC.");
        }

        if (startAtUtc.Second != 0 || startAtUtc.Millisecond != 0 || startAtUtc.Minute % 5 != 0)
        {
            throw new DomainValidationException("startAtUtc", ValidationCodes.Invalid, "The start must be on a 5-minute step.");
        }

        var length = endAtUtc - startAtUtc;
        if (length <= TimeSpan.Zero || length > MaxLength || length.Ticks % TimeSpan.FromMinutes(5).Ticks != 0)
        {
            throw new DomainValidationException("durationMinutes", ValidationCodes.Invalid, "The length must be positive, at most 12 hours, in 5-minute steps.");
        }
    }

    public void AddService(Guid serviceId, int durationMinutes)
    {
        if (_services.Count >= MaxServices)
        {
            throw new DomainValidationException("serviceIds", ValidationCodes.TooMany, $"At most {MaxServices} services.");
        }

        _services.Add(new AppointmentServiceItem(TenantId, Id, serviceId, durationMinutes, _services.Count));
    }
}

/// <summary>Where and when: the resources the booking service locks.</summary>
public sealed record AppointmentSlot(Guid BranchId, Guid DoctorId, Guid ChairId, DateTimeOffset StartAtUtc, DateTimeOffset EndAtUtc);

/// <summary>A planned service of the visit with the duration used when it was booked (AppointmentService in spec 09).</summary>
public sealed class AppointmentServiceItem : Entity, ITenantOwned
{
    private AppointmentServiceItem()
    {
    }

    internal AppointmentServiceItem(Guid tenantId, Guid appointmentId, Guid serviceId, int durationMinutes, int sortOrder)
    {
        TenantId = tenantId;
        AppointmentId = appointmentId;
        ServiceId = serviceId;
        DurationMinutes = durationMinutes;
        SortOrder = sortOrder;
    }

    public Guid TenantId { get; private set; }

    public Guid AppointmentId { get; private set; }

    public Guid ServiceId { get; private set; }

    public int DurationMinutes { get; private set; }

    public int SortOrder { get; private set; }
}

/// <summary>Every status an appointment had, with who and when (AppointmentStatusHistory in spec 09).</summary>
public sealed class AppointmentStatusChange : Entity, ITenantOwned
{
    public const int ReasonMaxLength = 200;

    private AppointmentStatusChange()
    {
    }

    public AppointmentStatusChange(Guid tenantId, Guid appointmentId, AppointmentStatus? from, AppointmentStatus to, string? reason, Guid? userId, DateTimeOffset nowUtc)
    {
        TenantId = tenantId;
        AppointmentId = appointmentId;
        FromStatus = from;
        ToStatus = to;
        Reason = FieldRules.Optional("reason", reason, ReasonMaxLength);
        ChangedByUserId = userId;
        ChangedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid AppointmentId { get; private set; }

    public AppointmentStatus? FromStatus { get; private set; }

    public AppointmentStatus ToStatus { get; private set; }

    public string? Reason { get; private set; }

    public Guid? ChangedByUserId { get; private set; }

    public DateTimeOffset ChangedAtUtc { get; private set; }
}

public enum AppointmentStatus
{
    Scheduled = 1,
    Confirmed = 2,
    Arrived = 3,
    InProgress = 4,
    Completed = 5,
    Cancelled = 6,
    NoShow = 7,
}

/// <summary>Who created the visit (v2.1: every appointment has a source).</summary>
public enum BookingSource
{
    /// <summary>At the front desk.</summary>
    Reception = 1,
    Phone = 2,
    WalkIn = 3,
    /// <summary>Phase 7: confirmed online booking.</summary>
    Marketplace = 4,
    /// <summary>Task 3.11: imported future appointments.</summary>
    Import = 5,
}

/// <summary>
/// The requested time cannot be booked (409 SLOT_UNAVAILABLE). <see cref="Reason"/> tells the user why: the doctor or
/// the chair is busy, the doctor does not work then, the branch is closed, or another booking holds the lock.
/// </summary>
public sealed class SlotUnavailableException : DomainException
{
    public SlotUnavailableException()
        : this(SlotUnavailableReasons.Busy)
    {
    }

    public SlotUnavailableException(string reason)
        : base($"The time slot is not available: {reason}.")
    {
        Reason = reason;
    }

    public SlotUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
        Reason = SlotUnavailableReasons.Busy;
    }

    public const string Code = "SLOT_UNAVAILABLE";

    public string Reason { get; }
}

public static class SlotUnavailableReasons
{
    public const string DoctorBusy = "doctorBusy";
    public const string ChairBusy = "chairBusy";
    public const string DoctorAbsent = "doctorAbsent";
    public const string OutsideShift = "outsideShift";
    public const string OutsideOpeningHours = "outsideOpeningHours";
    public const string ClosedDay = "closedDay";
    /// <summary>Another booking of the same doctor or chair holds the lock for too long; try again.</summary>
    public const string Busy = "busy";
}
