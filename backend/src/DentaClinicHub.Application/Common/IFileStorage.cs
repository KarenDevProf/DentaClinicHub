namespace DentaClinicHub.Application.Common;

/// <summary>
/// Private object storage for uploaded files (task 4.6, ADR 0028): Azure Blob Storage in production, Azurite in dev.
/// Objects are never public; the API reads them after checking permissions and streams them to the caller.
/// </summary>
public interface IFileStorage
{
    Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);

    /// <summary>The object's content, or null if there is no such object.</summary>
    Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

/// <summary>Virus check of a stored object (ClamAV in Docker, ADR 0028). Throws when the scanner cannot be reached.</summary>
public interface IMalwareScanner
{
    Task<MalwareScanResult> ScanAsync(Stream content, CancellationToken cancellationToken);
}

/// <param name="Signature">The detected signature when infected, or the scanner's error text.</param>
/// <param name="Error">The scanner answered but could not check this content (e.g. over its size limit).</param>
public sealed record MalwareScanResult(bool Infected, string? Signature, bool Error = false);
