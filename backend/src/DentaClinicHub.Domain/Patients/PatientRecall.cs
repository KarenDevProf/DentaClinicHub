using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Patients;

/// <summary>
/// "Invite again" item of the reception worklist (v2.1 §4, task 3.9): a patient had a service with a recall rule
/// (<see cref="Catalog.DentalService.RecallIntervalMonths"/>) completed, so a new visit is due N months later.
/// One row per patient and service, kept up to date by the Worker. A newer completed visit starts the item again.
/// The row holds the reception's contact marks only; nothing clinical.
/// </summary>
public sealed class PatientRecall : Entity, ITenantOwned, IAuditable
{
    public const int NoteMaxLength = 500;

    private PatientRecall()
    {
    }

    public PatientRecall(Guid tenantId, Guid patientId, Guid serviceId, Guid lastAppointmentId, DateTimeOffset lastVisitAtUtc, int intervalMonths)
    {
        TenantId = tenantId;
        PatientId = patientId;
        ServiceId = serviceId;
        Restart(lastAppointmentId, lastVisitAtUtc, intervalMonths);
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    public Guid ServiceId { get; private set; }

    /// <summary>The latest completed visit with this service.</summary>
    public Guid LastAppointmentId { get; private set; }

    public DateTimeOffset LastVisitAtUtc { get; private set; }

    public int IntervalMonths { get; private set; }

    /// <summary>Last visit + interval: from then on the patient is on the "time to invite" list.</summary>
    public DateTimeOffset DueAtUtc { get; private set; }

    public RecallStatus Status { get; private set; }

    /// <summary>For <see cref="RecallStatus.Postponed"/>: back on the list from this time.</summary>
    public DateTimeOffset? PostponedUntilUtc { get; private set; }

    public DateTimeOffset? LastContactAtUtc { get; private set; }

    public Guid? LastContactByUserId { get; private set; }

    public string? Note { get; private set; }

    /// <summary>
    /// Keeps the item in line with the catalog and the visits. Another latest completed visit makes it a new open item;
    /// a changed interval only moves the due date and keeps the reception's marks.
    /// </summary>
    public void Sync(Guid lastAppointmentId, DateTimeOffset lastVisitAtUtc, int intervalMonths)
    {
        if (lastAppointmentId != LastAppointmentId)
        {
            Restart(lastAppointmentId, lastVisitAtUtc, intervalMonths);
            return;
        }

        if (intervalMonths != IntervalMonths)
        {
            IntervalMonths = ValidateInterval(intervalMonths);
            DueAtUtc = LastVisitAtUtc.AddMonths(IntervalMonths);
        }
    }

    public void MarkContacted(string? note, Guid? userId, DateTimeOffset nowUtc)
    {
        SetContact(note, userId, nowUtc);
        Status = RecallStatus.Contacted;
        PostponedUntilUtc = null;
    }

    public void Postpone(DateTimeOffset untilUtc, string? note, Guid? userId, DateTimeOffset nowUtc)
    {
        if (untilUtc <= nowUtc)
        {
            throw new DomainValidationException("until", ValidationCodes.Invalid, "The new date must be in the future.");
        }

        SetContact(note, userId, nowUtc);
        Status = RecallStatus.Postponed;
        PostponedUntilUtc = untilUtc;
    }

    /// <summary>The patient does not want to come for this service; the item stays closed until a newer visit.</summary>
    public void Decline(string? note, Guid? userId, DateTimeOffset nowUtc)
    {
        SetContact(note, userId, nowUtc);
        Status = RecallStatus.Declined;
        PostponedUntilUtc = null;
    }

    /// <summary>Back to the list without a mark (a mark set by mistake).</summary>
    public void Reopen(Guid? userId, DateTimeOffset nowUtc)
    {
        Status = RecallStatus.Open;
        PostponedUntilUtc = null;
        LastContactByUserId = userId;
        LastContactAtUtc = nowUtc;
    }

    public static int ValidateInterval(int months) =>
        months is >= 1 and <= 60
            ? months
            : throw new DomainValidationException("recallIntervalMonths", ValidationCodes.Invalid, "Recall interval must be 1–60 months.");

    private void Restart(Guid lastAppointmentId, DateTimeOffset lastVisitAtUtc, int intervalMonths)
    {
        IntervalMonths = ValidateInterval(intervalMonths);
        LastAppointmentId = lastAppointmentId;
        LastVisitAtUtc = lastVisitAtUtc;
        DueAtUtc = lastVisitAtUtc.AddMonths(IntervalMonths);
        Status = RecallStatus.Open;
        PostponedUntilUtc = null;
        LastContactAtUtc = null;
        LastContactByUserId = null;
        Note = null;
    }

    private void SetContact(string? note, Guid? userId, DateTimeOffset nowUtc)
    {
        Note = FieldRules.Optional("note", note, NoteMaxLength);
        LastContactAtUtc = nowUtc;
        LastContactByUserId = userId;
    }
}

public enum RecallStatus
{
    /// <summary>Not contacted yet.</summary>
    Open = 1,

    /// <summary>Reached; still on the list until a visit is booked.</summary>
    Contacted = 2,

    /// <summary>Hidden until <see cref="PatientRecall.PostponedUntilUtc"/>.</summary>
    Postponed = 3,

    /// <summary>Refused; hidden until a newer completed visit.</summary>
    Declined = 4,
}
