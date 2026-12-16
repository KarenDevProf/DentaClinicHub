using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Staff;

/// <summary>
/// A period when a doctor does not see patients despite the weekly shifts (DoctorScheduleException and EmployeeAbsence
/// in spec section 07). Instants in UTC, half-open [start, end). ExternalBusy (v2.1 §3.3) means work in another clinic
/// and carries no details at all.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711", Justification = "Domain term from spec section 07 (DoctorScheduleException); not an exception type.")]
public sealed class DoctorScheduleException : Entity, ITenantOwned, IAuditable
{
    public const int NoteMaxLength = 200;

    /// <summary>Longest single period; longer absences are entered in parts (keeps typos like year 2207 out).</summary>
    public static readonly TimeSpan MaxLength = TimeSpan.FromDays(366);

    private DoctorScheduleException()
    {
    }

    public DoctorScheduleException(Guid tenantId, Guid membershipId, ScheduleExceptionKind kind, DateTimeOffset startAtUtc, DateTimeOffset endAtUtc, string? note)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new DomainValidationException("kind", ValidationCodes.Invalid, "Unknown kind.");
        }

        if (startAtUtc >= endAtUtc || endAtUtc - startAtUtc > MaxLength)
        {
            throw new DomainValidationException("end", ValidationCodes.Invalid, "The period must end after it starts and last at most a year.");
        }

        var trimmed = FieldRules.Optional("note", note, NoteMaxLength);
        if (kind == ScheduleExceptionKind.ExternalBusy && trimmed is not null)
        {
            throw new DomainValidationException("note", ValidationCodes.Invalid, "External busy time has no details.");
        }

        TenantId = tenantId;
        MembershipId = membershipId;
        Kind = kind;
        StartAtUtc = startAtUtc.ToUniversalTime();
        EndAtUtc = endAtUtc.ToUniversalTime();
        Note = trimmed;
    }

    public Guid TenantId { get; private set; }

    public Guid MembershipId { get; private set; }

    public ScheduleExceptionKind Kind { get; private set; }

    public DateTimeOffset StartAtUtc { get; private set; }

    public DateTimeOffset EndAtUtc { get; private set; }

    public string? Note { get; private set; }
}

/// <summary>All kinds block appointments the same way; the kind is for people reading the calendar.</summary>
public enum ScheduleExceptionKind
{
    Vacation = 0,
    SickLeave = 1,
    ExternalBusy = 2,
    Training = 3,
    Other = 4,
}
