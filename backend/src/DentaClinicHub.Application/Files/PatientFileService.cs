using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Files;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Files;
using DentaClinicHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Files;

/// <summary>
/// Medical files of a patient (task 4.6, ADR 0028). An upload is checked (format by content, size, name), stored under
/// an id-only key and handed to the virus check through the outbox; until the check passes the content is not given
/// out. Every list and every download is audited.
/// </summary>
public sealed class PatientFileService(
    IAppDbContext db,
    ITenantContext tenantContext,
    IPatientDataProtector protector,
    IFileStorage storage,
    TimeProvider clock)
{
    public const string AuditListType = "PatientFiles";
    public const string AuditFileType = "PatientFile";
    public const int MaxListed = 500;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Allowed = [FileFormats.Jpeg, FileFormats.Png, FileFormats.Pdf];

    /// <param name="content">The upload; read once to check it, hash it and store it.</param>
    public async Task<PatientFileDto> UploadAsync(Guid patientId, string? fileName, Stream content, long size, string? category, Guid? encounterId,
        int? tooth, string? description, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var tenantId = RequireTenant();
        var patient = await db.Patients.AsNoTracking().SingleOrDefaultAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        if (patient.IsArchived)
        {
            throw new DomainValidationException("patientId", ValidationCodes.Archived, "The patient card is archived.");
        }

        if (!Enum.TryParse<PatientFileCategory>(category, ignoreCase: false, out var kind) || !Enum.IsDefined(kind))
        {
            throw new DomainValidationException("category", ValidationCodes.Invalid, "Use Xray, Photo or Document.");
        }

        if (encounterId is { } eid && !await db.Encounters.AnyAsync(e => e.Id == eid && e.PatientId == patientId, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("encounterId", ValidationCodes.Invalid, "Not a visit of this patient.");
        }

        var note = Domain.Clinics.FieldRules.Optional("description", description, PatientFile.DescriptionMaxLength);

        await using var buffer = await BufferAsync(content, size, FileFormats.MaxPatientFileBytes, cancellationToken).ConfigureAwait(false);
        var header = new byte[FileFormats.HeaderLength];
        var read = await buffer.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        var contentType = FileFormats.Check(fileName, buffer.Length, header.AsSpan(0, read), FileFormats.MaxPatientFileBytes, Allowed);
        buffer.Position = 0;
        var sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(buffer, cancellationToken).ConfigureAwait(false));
        buffer.Position = 0;

        var now = clock.GetUtcNow();
        var file = new PatientFile(tenantId, patientId, encounterId, tooth, kind,
            protector.Protect(JsonSerializer.Serialize(new StoredMeta(FileFormats.SafeName(fileName), note), Json)),
            contentType, buffer.Length, sha, tenantContext.UserId, now);

        // Content first: if saving the row fails, an unreferenced object is left, never a row without content.
        await storage.PutAsync(file.StorageKey, buffer, contentType, cancellationToken).ConfigureAwait(false);
        db.PatientFiles.Add(file);
        db.OutboxMessages.Add(new OutboxMessage(tenantId, FileUploadedEvent.Type,
            JsonSerializer.Serialize(new FileUploadedEvent(file.Id, FileUploadedEvent.PatientFile), Json), now));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToDtosAsync([file], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>The patient's files, newest first, optionally only those of a visit or a tooth.</summary>
    public async Task<IReadOnlyList<PatientFileDto>> ListAsync(Guid patientId, Guid? encounterId, int? tooth, CancellationToken cancellationToken)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }

        var files = await db.PatientFiles.AsNoTracking()
            .Where(f => f.PatientId == patientId && (encounterId == null || f.EncounterId == encounterId) && (tooth == null || f.Tooth == tooth))
            .OrderByDescending(f => f.UploadedAtUtc).Take(MaxListed)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var result = await ToDtosAsync(files, cancellationToken).ConfigureAwait(false);
        Audit("Viewed", AuditListType, patientId);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    /// The content of a clean, not withdrawn file. A file still being checked, infected or withdrawn answers 400 with
    /// code notScanned or invalidTransition; another clinic's file is 404.
    /// </summary>
    public async Task<FileContent> OpenAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var file = await db.PatientFiles.AsNoTracking().SingleOrDefaultAsync(f => f.Id == fileId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        if (file.IsWithdrawn)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The file was withdrawn.");
        }

        if (file.ScanStatus != ScanStatus.Clean)
        {
            throw new DomainValidationException("scanStatus", ValidationCodes.NotScanned, "The file has not passed the virus check.");
        }

        var stream = await storage.OpenReadAsync(file.StorageKey, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        Audit("Downloaded", AuditFileType, file.Id);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new FileContent(stream, file.ContentType, Meta(file).FileName);
    }

    /// <summary>A wrong upload is withdrawn with a reason; the row and the object stay (medical records are kept).</summary>
    public async Task<PatientFileDto> WithdrawAsync(Guid fileId, PatientFileWithdrawRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var file = await db.PatientFiles.SingleOrDefaultAsync(f => f.Id == fileId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        file.Withdraw(request.Reason, tenantContext.UserId, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToDtosAsync([file], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>
    /// Copies the upload into memory, at most <paramref name="maxBytes"/> + 1 bytes, so its length is known and it can be
    /// read three times (check, hash, store). A body larger than declared is still refused.
    /// </summary>
    internal static async Task<MemoryStream> BufferAsync(Stream content, long declaredSize, long maxBytes, CancellationToken cancellationToken)
    {
        if (declaredSize > maxBytes)
        {
            throw new DomainValidationException("file", ValidationCodes.TooLarge, $"At most {maxBytes / 1024 / 1024} MB.");
        }

        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = await content.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + n > maxBytes)
            {
                await buffer.DisposeAsync().ConfigureAwait(false);
                throw new DomainValidationException("file", ValidationCodes.TooLarge, $"At most {maxBytes / 1024 / 1024} MB.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, n), cancellationToken).ConfigureAwait(false);
        }

        buffer.Position = 0;
        return buffer;
    }

    private void Audit(string action, string entityType, Guid entityId) =>
        db.AuditLog.Add(new AuditLogEntry(RequireTenant(), tenantContext.UserId, action, entityType, entityId.ToString(), clock.GetUtcNow(),
            Activity.Current?.TraceId.ToString(), null));

    private Guid RequireTenant() => tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");

    private StoredMeta Meta(PatientFile file) =>
        JsonSerializer.Deserialize<StoredMeta>(protector.Unprotect(file.ProtectedContent), Json) ?? new StoredMeta("file", null);

    private async Task<List<PatientFileDto>> ToDtosAsync(List<PatientFile> files, CancellationToken cancellationToken)
    {
        var userIds = files.SelectMany(f => new[] { f.UploadedByUserId, f.WithdrawnByUserId }).Where(u => u is not null).Select(u => u!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        string? Name(Guid? id) => id is { } v && names.TryGetValue(v, out var n) ? n : null;
        return
        [
            .. files.Select(f =>
            {
                var meta = Meta(f);
                return new PatientFileDto(f.Id, f.PatientId, f.Category.ToString(), meta.FileName, meta.Description, f.ContentType, f.Size, f.EncounterId,
                    f.Tooth, f.ScanStatus.ToString(), Name(f.UploadedByUserId), f.UploadedAtUtc, f.WithdrawnAtUtc, Name(f.WithdrawnByUserId),
                    f.WithdrawnReason);
            }),
        ];
    }

    /// <summary>The stored shape (encrypted as a whole); new fields must be optional so old rows still read.</summary>
    private sealed record StoredMeta(string FileName, string? Description);
}
