using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Files;

public enum PatientFileCategory
{
    Xray = 0,
    Photo = 1,
    Document = 2,
}

/// <summary>
/// A medical file of a patient (task 4.6, spec 22): an X-ray, a photo or a document, optionally of a visit and a tooth.
/// The content lives in private object storage under a key made of ids only; this row holds the metadata. The name and
/// description are encrypted (they may describe the patient). The content is given out only once the virus check
/// passed. Never deleted: a wrong upload is withdrawn with a reason and its content is no longer given out.
/// </summary>
public sealed class PatientFile : Entity, ITenantOwned, IAuditable
{
    public const int DescriptionMaxLength = 500;
    public const int ReasonMaxLength = 500;
    public const int SignatureMaxLength = 200;

    private PatientFile()
    {
        ProtectedContent = string.Empty;
        ContentType = string.Empty;
        StorageKey = string.Empty;
        Sha256 = string.Empty;
    }

    public PatientFile(Guid tenantId, Guid patientId, Guid? encounterId, int? tooth, PatientFileCategory category, string protectedContent,
        string contentType, long size, string sha256, Guid? userId, DateTimeOffset nowUtc)
    {
        if (tooth is { } t && !Fdi.IsValid(t))
        {
            throw new DomainValidationException("tooth", ValidationCodes.Invalid, "Not an FDI tooth number.");
        }

        if (!Enum.IsDefined(category))
        {
            throw new DomainValidationException("category", ValidationCodes.Invalid, "Use Xray, Photo or Document.");
        }

        ArgumentException.ThrowIfNullOrEmpty(protectedContent);
        TenantId = tenantId;
        PatientId = patientId;
        EncounterId = encounterId;
        Tooth = tooth;
        Category = category;
        ProtectedContent = protectedContent;
        ContentType = contentType;
        Size = size;
        Sha256 = sha256;
        StorageKey = KeyFor(tenantId, Id);
        ScanStatus = ScanStatus.Pending;
        UploadedByUserId = userId;
        UploadedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    public Guid? EncounterId { get; private set; }

    public int? Tooth { get; private set; }

    public PatientFileCategory Category { get; private set; }

    /// <summary>Original file name and description as encrypted JSON (ADR 0023).</summary>
    public string ProtectedContent { get; private set; }

    /// <summary>Detected from the content: image/jpeg, image/png or application/pdf.</summary>
    public string ContentType { get; private set; }

    public long Size { get; private set; }

    /// <summary>Hex SHA-256 of the content, to check what is read back and to spot duplicates.</summary>
    public string Sha256 { get; private set; }

    /// <summary>Object key: ids only, never a user-given name.</summary>
    public string StorageKey { get; private set; }

    public ScanStatus ScanStatus { get; private set; }

    public string? ScanSignature { get; private set; }

    public DateTimeOffset? ScannedAtUtc { get; private set; }

    public Guid? UploadedByUserId { get; private set; }

    public DateTimeOffset UploadedAtUtc { get; private set; }

    public DateTimeOffset? WithdrawnAtUtc { get; private set; }

    public Guid? WithdrawnByUserId { get; private set; }

    public string? WithdrawnReason { get; private set; }

    public bool IsWithdrawn => WithdrawnAtUtc is not null;

    /// <summary>Clean and not withdrawn: the only state in which the content is given out.</summary>
    public bool IsAvailable => ScanStatus == ScanStatus.Clean && !IsWithdrawn;

    public static string KeyFor(Guid tenantId, Guid fileId) => $"patient-files/{tenantId:N}/{fileId:N}";

    /// <summary>Records the virus check once; a later repeat of the same check (at-least-once delivery) changes nothing.</summary>
    public bool SetScanResult(ScanStatus status, string? signature, DateTimeOffset nowUtc)
    {
        if (ScanStatus != ScanStatus.Pending)
        {
            return false;
        }

        ScanStatus = status == ScanStatus.Pending ? throw new ArgumentOutOfRangeException(nameof(status)) : status;
        ScanSignature = signature is null ? null : signature[..Math.Min(signature.Length, SignatureMaxLength)];
        ScannedAtUtc = nowUtc;
        return true;
    }

    public void Withdraw(string? reason, Guid? userId, DateTimeOffset nowUtc)
    {
        if (IsWithdrawn)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "Already withdrawn.");
        }

        WithdrawnReason = Clinics.FieldRules.Required("reason", reason, ReasonMaxLength);
        WithdrawnByUserId = userId;
        WithdrawnAtUtc = nowUtc;
    }
}

/// <summary>
/// A clinic logo (task 4.6; deferred from phase 2): a public picture kept apart from medical files. Each upload is a
/// new row; the logo shown is the latest clean one that was not removed.
/// </summary>
public sealed class ClinicLogo : Entity, ITenantOwned, IAuditable
{
    private ClinicLogo()
    {
        ContentType = string.Empty;
        StorageKey = string.Empty;
    }

    public ClinicLogo(Guid tenantId, string contentType, long size, Guid? userId, DateTimeOffset nowUtc)
    {
        TenantId = tenantId;
        ContentType = contentType;
        Size = size;
        StorageKey = $"clinic-logos/{tenantId:N}/{Id:N}";
        UploadedByUserId = userId;
        UploadedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public string ContentType { get; private set; }

    public long Size { get; private set; }

    public string StorageKey { get; private set; }

    public ScanStatus ScanStatus { get; private set; }

    public DateTimeOffset? ScannedAtUtc { get; private set; }

    public Guid? UploadedByUserId { get; private set; }

    public DateTimeOffset UploadedAtUtc { get; private set; }

    public DateTimeOffset? RemovedAtUtc { get; private set; }

    public bool SetScanResult(ScanStatus status, DateTimeOffset nowUtc)
    {
        if (ScanStatus != ScanStatus.Pending)
        {
            return false;
        }

        ScanStatus = status == ScanStatus.Pending ? throw new ArgumentOutOfRangeException(nameof(status)) : status;
        ScannedAtUtc = nowUtc;
        return true;
    }

    public void Remove(DateTimeOffset nowUtc) => RemovedAtUtc ??= nowUtc;
}
