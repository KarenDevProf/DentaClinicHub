using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinical;

/// <summary>
/// One saved version of a patient's medical history. Append-only: a change is a new version with its author and time,
/// earlier versions stay (spec 14/15: no hidden changes). The content is encrypted by the application before it is
/// stored, so the table holds no readable medical text.
/// </summary>
public sealed class MedicalHistoryRevision : Entity, ITenantOwned, IAuditable
{
    private MedicalHistoryRevision()
    {
        ProtectedContent = string.Empty;
    }

    public MedicalHistoryRevision(Guid tenantId, Guid patientId, int version, string protectedContent, Guid? authorUserId, DateTimeOffset nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        ArgumentException.ThrowIfNullOrEmpty(protectedContent);
        TenantId = tenantId;
        PatientId = patientId;
        Version = version;
        ProtectedContent = protectedContent;
        AuthorUserId = authorUserId;
        CreatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>1, 2, 3… per patient; unique, so two saves of the same version cannot both win.</summary>
    public int Version { get; private set; }

    /// <summary>The <see cref="MedicalHistory"/> as encrypted JSON.</summary>
    public string ProtectedContent { get; private set; }

    public Guid? AuthorUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
}
