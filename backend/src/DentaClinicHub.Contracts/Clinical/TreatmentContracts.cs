namespace DentaClinicHub.Contracts.Clinical;

/// <param name="Code">An ICD-10 code from GET /diagnosis-codes; optional when Text is given.</param>
/// <param name="Text">Free text; optional when Code is given.</param>
public sealed record AddDiagnosisRequest(int? Tooth, string? Code, string? Text);

/// <param name="Reason">Why a diagnosis is withdrawn or a procedure voided; required and kept.</param>
public sealed record WithdrawRequest(string Reason);

public sealed record DiagnosisDto(
    Guid Id,
    Guid EncounterId,
    int? Tooth,
    string? Code,
    string? Text,
    string? CreatedBy,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? WithdrawnAtUtc,
    string? WithdrawnBy,
    string? WithdrawnReason);

/// <param name="Surfaces">Surfaces of the tooth; empty = the whole tooth.</param>
/// <param name="Note">Optional comment kept with the tooth record when the service changes the dental chart.</param>
/// <param name="TreatmentPlanItemId">The plan item this procedure does (task 4.5): same patient, service and tooth; the item becomes done.</param>
public sealed record AddProcedureRequest(Guid ServiceId, int? Tooth, IReadOnlyList<string>? Surfaces, string? Note, Guid? TreatmentPlanItemId = null);

/// <param name="ChartCondition">What the procedure left on the tooth in the dental chart, if anything.</param>
public sealed record ProcedureDto(
    Guid Id,
    Guid EncounterId,
    Guid ServiceId,
    string ServiceName,
    int? Tooth,
    IReadOnlyList<string> Surfaces,
    string? ChartCondition,
    string DoctorName,
    string? PerformedBy,
    DateTimeOffset PerformedAtUtc,
    DateTimeOffset? VoidedAtUtc,
    string? VoidReason,
    Guid? TreatmentPlanItemId);

/// <summary>Diagnoses and procedures of a visit, in the order they were added.</summary>
public sealed record EncounterTreatmentResponse(IReadOnlyList<DiagnosisDto> Diagnoses, IReadOnlyList<ProcedureDto> Procedures);

/// <param name="Before">The tooth just before this visit changed it (null = no data).</param>
/// <param name="After">The tooth as this visit left it.</param>
public sealed record ToothChangeDto(int Tooth, ToothRecordDto? Before, ToothRecordDto After);
