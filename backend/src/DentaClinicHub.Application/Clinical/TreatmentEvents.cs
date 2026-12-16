namespace DentaClinicHub.Application.Clinical;

/// <summary>
/// Outbox payload written with a done procedure (task 4.4), for invoices in phase 5. Ids only, no medical data; the
/// procedure id is the idempotency key, so a repeated delivery bills once.
/// </summary>
public sealed record ProcedurePerformedEvent(Guid ProcedureId, Guid EncounterId, Guid PatientId, Guid ServiceId, Guid DoctorId)
{
    public const string Type = "clinical.procedure-performed";
}

/// <summary>Outbox payload written when a procedure recorded by mistake is voided (task 4.4).</summary>
public sealed record ProcedureVoidedEvent(Guid ProcedureId, Guid EncounterId)
{
    public const string Type = "clinical.procedure-voided";
}
