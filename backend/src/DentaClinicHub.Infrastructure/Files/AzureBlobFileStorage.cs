using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using DentaClinicHub.Application.Common;
using Microsoft.Extensions.Options;

namespace DentaClinicHub.Infrastructure.Files;

/// <summary>
/// <see cref="IFileStorage"/> on Azure Blob Storage (Azurite in dev). The container is private; objects are never
/// overwritten (a key is a new id), and reads go through the API only — no SAS or public links are issued.
/// </summary>
internal sealed class AzureBlobFileStorage(IOptions<FileStorageOptions> options) : IFileStorage
{
    private readonly Lazy<Task<BlobContainerClient>> _container = new(async () =>
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ConnectionString))
        {
            throw new InvalidOperationException("FileStorage:ConnectionString is not configured.");
        }

        var container = new BlobContainerClient(o.ConnectionString, o.Container);
        await container.CreateIfNotExistsAsync(PublicAccessType.None).ConfigureAwait(false);
        return container;
    });

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        var blob = (await _container.Value.ConfigureAwait(false)).GetBlobClient(key);
        await blob.UploadAsync(content, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        var blob = (await _container.Value.ConfigureAwait(false)).GetBlobClient(key);
        try
        {
            return await blob.OpenReadAsync(new BlobOpenReadOptions(allowModifications: false), cancellationToken).ConfigureAwait(false);
        }
        catch (RequestFailedException e) when (e.Status == 404)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var blob = (await _container.Value.ConfigureAwait(false)).GetBlobClient(key);
        await blob.DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
