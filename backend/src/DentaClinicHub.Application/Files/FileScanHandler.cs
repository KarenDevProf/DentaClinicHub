using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Platform;
using DentaClinicHub.Domain.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DentaClinicHub.Application.Files;

/// <summary>
/// Worker: virus check of a stored upload (task 4.6, ADR 0028). Clean files become available; an infected file's object
/// is deleted at once and the row keeps the signature. If the scanner cannot be reached the handler fails and the outbox
/// retries later, the file stays Pending and is not given out. Idempotent: a checked file is not checked again.
/// </summary>
public sealed partial class FileScanHandler(IAppDbContext db, IFileStorage storage, IMalwareScanner scanner, TimeProvider clock, ILogger<FileScanHandler> logger)
    : IOutboxHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string MessageType => FileUploadedEvent.Type;

    public string Name => "files.virus-scan";

    public async Task HandleAsync(OutboxEnvelope message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var payload = JsonSerializer.Deserialize<FileUploadedEvent>(message.Payload, Json) ?? throw new InvalidOperationException("Empty payload.");
        if (payload.Kind == FileUploadedEvent.PatientFile)
        {
            var file = await db.PatientFiles.SingleOrDefaultAsync(f => f.Id == payload.FileId, cancellationToken).ConfigureAwait(false);
            if (file is null || file.ScanStatus != ScanStatus.Pending)
            {
                return;
            }

            var (status, signature) = await ScanAsync(file.StorageKey, cancellationToken).ConfigureAwait(false);
            file.SetScanResult(status, signature, clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        else if (payload.Kind == FileUploadedEvent.ClinicLogo)
        {
            var logo = await db.ClinicLogos.SingleOrDefaultAsync(l => l.Id == payload.FileId, cancellationToken).ConfigureAwait(false);
            if (logo is null || logo.ScanStatus != ScanStatus.Pending)
            {
                return;
            }

            var (status, _) = await ScanAsync(logo.StorageKey, cancellationToken).ConfigureAwait(false);
            logo.SetScanResult(status, clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<(ScanStatus Status, string? Signature)> ScanAsync(string key, CancellationToken cancellationToken)
    {
        var content = await storage.OpenReadAsync(key, cancellationToken).ConfigureAwait(false);
        if (content is null)
        {
            LogMissing(logger, key);
            return (ScanStatus.Failed, null);
        }

        MalwareScanResult result;
        await using (content.ConfigureAwait(false))
        {
            result = await scanner.ScanAsync(content, cancellationToken).ConfigureAwait(false);
        }

        if (result.Error)
        {
            LogScanError(logger, key, result.Signature);
            return (ScanStatus.Failed, null);
        }

        if (!result.Infected)
        {
            return (ScanStatus.Clean, null);
        }

        // Quarantine by removal: the object is never served, and nothing infected stays in storage.
        LogInfected(logger, key, result.Signature);
        await storage.DeleteAsync(key, cancellationToken).ConfigureAwait(false);
        return (ScanStatus.Infected, result.Signature);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stored object {Key} is missing; marked as failed.")]
    private static partial void LogMissing(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The scanner could not check {Key}: {Error}; kept back.")]
    private static partial void LogScanError(ILogger logger, string key, string? error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stored object {Key} is infected ({Signature}); deleted.")]
    private static partial void LogInfected(ILogger logger, string key, string? signature);
}
