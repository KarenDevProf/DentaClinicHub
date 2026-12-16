using System.Collections.Concurrent;
using System.Text;
using DentaClinicHub.Application.Common;

namespace DentaClinicHub.IntegrationTests.Support;

/// <summary>Object storage in memory for API tests; the Azure implementation is tested against Azurite separately.</summary>
internal sealed class InMemoryFileStorage : IFileStorage
{
    public ConcurrentDictionary<string, (byte[] Content, string ContentType)> Objects { get; } = new(StringComparer.Ordinal);

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        if (!Objects.TryAdd(key, (copy.ToArray(), contentType)))
        {
            throw new InvalidOperationException("Objects are never overwritten.");
        }
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult<Stream?>(Objects.TryGetValue(key, out var o) ? new MemoryStream(o.Content, writable: false) : null);

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        Objects.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

/// <summary>Flags content containing the EICAR test string, like ClamAV does for the EICAR test file.</summary>
internal sealed class FakeMalwareScanner : IMalwareScanner
{
    public const string Eicar = "EICAR-STANDARD-ANTIVIRUS-TEST-FILE";

    public async Task<MalwareScanResult> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        return Encoding.ASCII.GetString(copy.ToArray()).Contains(Eicar, StringComparison.Ordinal)
            ? new MalwareScanResult(true, "Eicar-Test-Signature")
            : new MalwareScanResult(false, null);
    }
}
