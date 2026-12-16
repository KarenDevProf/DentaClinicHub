using System.Text.Json;
using DentaClinicHub.Application.Platform;
using DentaClinicHub.Application.Scheduling;

namespace DentaClinicHub.Application.Patients;

/// <summary>Worker: a completed visit updates that patient's recall items within seconds (task 3.9). Idempotent.</summary>
public sealed class RecallOnVisitCompleted(RecallService recalls) : IOutboxHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string MessageType => AppointmentCompletedEvent.Type;

    public string Name => "patients.recall-recalculate";

    public async Task HandleAsync(OutboxEnvelope message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var payload = JsonSerializer.Deserialize<AppointmentCompletedEvent>(message.Payload, Json)
            ?? throw new InvalidOperationException("Empty payload.");
        await recalls.RecalculateAsync(payload.PatientId, cancellationToken).ConfigureAwait(false);
    }
}
