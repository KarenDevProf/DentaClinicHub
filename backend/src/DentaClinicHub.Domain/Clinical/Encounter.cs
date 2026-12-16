using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinical;

public enum EncounterStatus
{
    Open = 0,
    Completed = 1,
}

/// <summary>
/// The doctor's work on one visit (spec 15): starts with "Start visit" on an arrived appointment and ends with
/// "Complete visit". One per appointment. The clinical note and, in later tasks, findings, diagnoses and procedures
/// belong to it.
/// </summary>
public sealed class Encounter : Entity, ITenantOwned, IAuditable
{
    private Encounter()
    {
    }

    public Encounter(Guid tenantId, Guid appointmentId, Guid patientId, Guid doctorId, Guid branchId, DateTimeOffset startedAtUtc)
    {
        TenantId = tenantId;
        AppointmentId = appointmentId;
        PatientId = patientId;
        DoctorId = doctorId;
        BranchId = branchId;
        StartedAtUtc = startedAtUtc;
        Status = EncounterStatus.Open;
    }

    public Guid TenantId { get; private set; }

    public Guid AppointmentId { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>The doctor's membership (the appointment's doctor).</summary>
    public Guid DoctorId { get; private set; }

    public Guid BranchId { get; private set; }

    public DateTimeOffset StartedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public EncounterStatus Status { get; private set; }

    public void Complete(DateTimeOffset nowUtc)
    {
        if (Status == EncounterStatus.Completed)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The visit is already completed.");
        }

        Status = EncounterStatus.Completed;
        CompletedAtUtc = nowUtc;
    }
}
