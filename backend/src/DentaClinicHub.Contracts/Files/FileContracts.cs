namespace DentaClinicHub.Contracts.Files;

/// <param name="Category">Xray, Photo or Document.</param>
/// <param name="ContentType">Detected from the content: image/jpeg, image/png or application/pdf.</param>
/// <param name="ScanStatus">Pending, Clean, Infected or Failed. The content is given out only when Clean.</param>
public sealed record PatientFileDto(
    Guid Id,
    Guid PatientId,
    string Category,
    string FileName,
    string? Description,
    string ContentType,
    long Size,
    Guid? EncounterId,
    int? Tooth,
    string ScanStatus,
    string? UploadedBy,
    DateTimeOffset UploadedAtUtc,
    DateTimeOffset? WithdrawnAtUtc,
    string? WithdrawnBy,
    string? WithdrawnReason);

public sealed record PatientFileWithdrawRequest(string Reason);

/// <param name="Status">None, Pending (being checked), Ready or Rejected (the latest upload did not pass the check).</param>
/// <param name="Version">Changes with every new logo; for cache-safe links.</param>
public sealed record ClinicLogoResponse(string Status, Guid? Version);
