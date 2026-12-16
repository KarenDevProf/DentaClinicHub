using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Patients;

/// <summary>
/// Administrative note on the card ("prefers mornings", "call the mother"). Not a clinical note: those come with
/// encounters in phase 4 and live behind MedicalRecords.* permissions. Removal hides the note; the row and the
/// audit trail stay.
/// </summary>
public sealed class PatientNote : Entity, ITenantOwned, IAuditable
{
    public const int TextMaxLength = 2000;

    private PatientNote()
    {
        Text = string.Empty;
    }

    public PatientNote(Guid tenantId, Guid patientId, string? text, Guid? authorUserId, DateTimeOffset nowUtc)
    {
        TenantId = tenantId;
        PatientId = patientId;
        Text = FieldRules.Required("text", text, TextMaxLength);
        AuthorUserId = authorUserId;
        CreatedAtUtc = UpdatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    public string Text { get; private set; }

    public Guid? AuthorUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsRemoved { get; private set; }

    public void Edit(string? text, DateTimeOffset nowUtc)
    {
        Text = FieldRules.Required("text", text, TextMaxLength);
        UpdatedAtUtc = nowUtc;
    }

    public void Remove() => IsRemoved = true;
}
