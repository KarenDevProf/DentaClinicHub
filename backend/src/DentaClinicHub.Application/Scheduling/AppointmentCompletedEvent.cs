namespace DentaClinicHub.Application.Scheduling;

/// <summary>Outbox payload written when a visit is completed. Ids only, no medical data.</summary>
public sealed record AppointmentCompletedEvent(Guid AppointmentId, Guid PatientId)
{
    public const string Type = "scheduling.appointment-completed";
}
