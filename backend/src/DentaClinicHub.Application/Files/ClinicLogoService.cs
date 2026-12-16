using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Files;
using DentaClinicHub.Domain.Files;
using DentaClinicHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Files;

/// <summary>
/// The clinic logo (task 4.6): JPEG or PNG up to 1 MB, kept apart from medical files and virus-checked like them.
/// The logo shown is the latest clean upload; a newer one replaces it once it passes the check.
/// </summary>
public sealed class ClinicLogoService(IAppDbContext db, ITenantContext tenantContext, IFileStorage storage, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Allowed = [FileFormats.Jpeg, FileFormats.Png];

    public async Task<ClinicLogoResponse> GetAsync(CancellationToken cancellationToken)
    {
        var latest = await db.ClinicLogos.AsNoTracking().Where(l => l.RemovedAtUtc == null)
            .OrderByDescending(l => l.UploadedAtUtc).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var shown = await CurrentAsync(cancellationToken).ConfigureAwait(false);
        var status = latest is null ? "None"
            : latest.ScanStatus == ScanStatus.Pending ? "Pending"
            : latest.ScanStatus == ScanStatus.Clean ? "Ready"
            : "Rejected";
        return new ClinicLogoResponse(status, shown?.Id);
    }

    public async Task<ClinicLogoResponse> UploadAsync(string? fileName, Stream content, long size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");
        await using var buffer = await PatientFileService.BufferAsync(content, size, FileFormats.MaxLogoBytes, cancellationToken).ConfigureAwait(false);
        var header = new byte[FileFormats.HeaderLength];
        var read = await buffer.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        var contentType = FileFormats.Check(fileName, buffer.Length, header.AsSpan(0, read), FileFormats.MaxLogoBytes, Allowed);
        buffer.Position = 0;

        var now = clock.GetUtcNow();
        var logo = new ClinicLogo(tenantId, contentType, buffer.Length, tenantContext.UserId, now);
        await storage.PutAsync(logo.StorageKey, buffer, contentType, cancellationToken).ConfigureAwait(false);
        db.ClinicLogos.Add(logo);
        db.OutboxMessages.Add(new OutboxMessage(tenantId, FileUploadedEvent.Type,
            JsonSerializer.Serialize(new FileUploadedEvent(logo.Id, FileUploadedEvent.ClinicLogo), Json), now));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await GetAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<FileContent> OpenAsync(CancellationToken cancellationToken)
    {
        var logo = await CurrentAsync(cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException();
        var stream = await storage.OpenReadAsync(logo.StorageKey, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException();
        return new FileContent(stream, logo.ContentType, logo.ContentType == FileFormats.Png ? "logo.png" : "logo.jpg");
    }

    /// <summary>The clinic goes back to no logo; the stored objects are removed.</summary>
    public async Task<ClinicLogoResponse> RemoveAsync(CancellationToken cancellationToken)
    {
        var logos = await db.ClinicLogos.Where(l => l.RemovedAtUtc == null).ToListAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        foreach (var logo in logos)
        {
            logo.Remove(now);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        foreach (var logo in logos)
        {
            await storage.DeleteAsync(logo.StorageKey, cancellationToken).ConfigureAwait(false);
        }

        return await GetAsync(cancellationToken).ConfigureAwait(false);
    }

    private Task<ClinicLogo?> CurrentAsync(CancellationToken cancellationToken) =>
        db.ClinicLogos.AsNoTracking().Where(l => l.RemovedAtUtc == null && l.ScanStatus == ScanStatus.Clean)
            .OrderByDescending(l => l.UploadedAtUtc).FirstOrDefaultAsync(cancellationToken);
}
