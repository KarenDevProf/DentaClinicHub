namespace DentaClinicHub.Infrastructure.Files;

/// <summary>Private object storage (ADR 0028). Dev: Azurite in docker compose; production: Azure Blob Storage.</summary>
public sealed class FileStorageOptions
{
    public const string Section = "FileStorage";

    /// <summary>Azure Storage connection string (secret in production).</summary>
    public string? ConnectionString { get; set; }

    /// <summary>A private container; created without public access if missing.</summary>
    public string Container { get; set; } = "dch-files";
}

/// <summary>ClamAV daemon (clamd) reached over TCP, e.g. the clamav container in docker compose.</summary>
public sealed class ClamAvOptions
{
    public const string Section = "ClamAv";

    public string Host { get; set; } = "localhost";

    public int Port { get; set; } = 3310;

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);
}
