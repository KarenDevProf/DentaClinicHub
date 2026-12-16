namespace DentaClinicHub.Application.Files;

/// <summary>Outbox: an object was stored and waits for the virus check. Ids only.</summary>
/// <param name="Kind">patient-file or clinic-logo.</param>
public sealed record FileUploadedEvent(Guid FileId, string Kind)
{
    public const string Type = "files.uploaded";
    public const string PatientFile = "patient-file";
    public const string ClinicLogo = "clinic-logo";
}

/// <summary>A file's content to stream back to the caller.</summary>
public sealed record FileContent(Stream Content, string ContentType, string FileName);
