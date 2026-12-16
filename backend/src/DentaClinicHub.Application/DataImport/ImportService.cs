using System.Security.Cryptography;
using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Patients;
using DentaClinicHub.Contracts.DataImport;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.DataImport;

/// <summary>
/// Import of patients and of the price list from Excel/CSV (v2.1 §4, task 3.10, ADR 0020). Upload keeps the rows in a
/// draft batch; the preview checks them against the clinic's data on every read; commit re-checks and creates everything
/// in one transaction under a per-clinic lock. Until commit nothing reaches the patient list or the catalog.
/// </summary>
public sealed class ImportService(
    IAppDbContext db,
    ITenantContext tenantContext,
    ISpreadsheetFiles files,
    IResourceLocks locks,
    ITenantCounters counters,
    PatientService patients,
    Scheduling.BookingService booking,
    TimeProvider clock)
{
    public const long MaxFileBytes = 5 * 1024 * 1024;
    public const int HistorySize = 20;

    public async Task<DownloadFile> TemplateAsync(ImportKind kind, string? format, string? language, CancellationToken cancellationToken)
    {
        var spreadsheet = format switch
        {
            null or "" or "xlsx" => SpreadsheetFormat.Xlsx,
            "csv" => SpreadsheetFormat.Csv,
            _ => throw new DomainValidationException("format", ValidationCodes.Invalid, "Use xlsx or csv."),
        };
        var labels = language is "ru" or "en" ? language : "hy";
        using var buffer = new MemoryStream();
        await files.WriteAsync(buffer, spreadsheet, ImportFields.TemplateHeaders(kind, labels), cancellationToken).ConfigureAwait(false);
        return spreadsheet == SpreadsheetFormat.Xlsx
            ? new DownloadFile(buffer.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{KindName(kind)}-{labels}.xlsx")
            : new DownloadFile(buffer.ToArray(), "text/csv; charset=utf-8", $"{KindName(kind)}-{labels}.csv");
    }

    public async Task<ImportBatchResponse> UploadAsync(ImportKind kind, string? fileName, Stream content, long length, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var tenantId = RequireTenant();
        if (length <= 0)
        {
            throw new DomainValidationException("file", ValidationCodes.Required, "Choose a file.");
        }

        if (length > MaxFileBytes)
        {
            throw new DomainValidationException("file", ValidationCodes.TooLong, "The file is larger than 5 MB.");
        }

        var format = Path.GetExtension(fileName ?? string.Empty).ToUpperInvariant() switch
        {
            ".XLSX" => SpreadsheetFormat.Xlsx,
            ".CSV" => SpreadsheetFormat.Csv,
            _ => throw new DomainValidationException("file", ValidationCodes.Invalid, "Use an .xlsx or .csv file."),
        };

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (buffer.Length > MaxFileBytes)
        {
            throw new DomainValidationException("file", ValidationCodes.TooLong, "The file is larger than 5 MB.");
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
        buffer.Position = 0;
        var table = await files.ReadAsync(buffer, format, cancellationToken).ConfigureAwait(false);
        if (table.Rows.Count == 0)
        {
            throw new DomainValidationException("file", ValidationCodes.Required, "The file has no data rows.");
        }

        if (table.Rows.Count > ImportBatch.MaxRowsFor(kind) || table.Headers.Count > ImportBatch.MaxColumns)
        {
            throw new DomainValidationException(
                "file", ValidationCodes.TooMany, $"Up to {ImportBatch.MaxRowsFor(kind)} rows and {ImportBatch.MaxColumns} columns in one file.");
        }

        var batch = new ImportBatch(
            tenantId, kind, fileName!, hash, ImportCells.Serialize(table.Headers), ImportCells.Serialize(ImportFields.AutoMap(kind, table.Headers)),
            table.Rows.Count, tenantContext.UserId, clock.GetUtcNow());
        var rows = table.Rows.Select(r => new ImportRow(tenantId, batch.Id, r.RowNumber, ImportCells.Serialize(r.Cells))).ToList();
        db.ImportBatches.Add(batch);
        db.ImportRows.AddRange(rows);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(batch, rows, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ImportBatchResponse> GetAsync(ImportKind kind, Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await LoadAsync(kind, batchId, cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(batch, await RowsAsync(batchId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ImportBatchResponse> SaveMappingAsync(ImportKind kind, Guid batchId, SaveImportMappingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var batch = await LoadAsync(kind, batchId, cancellationToken).ConfigureAwait(false);
        batch.EnsureDraft();
        var headers = Headers(batch);
        var keys = ImportFields.For(kind).Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        var mapping = new Dictionary<string, int>();
        foreach (var (key, index) in request.Mapping ?? new Dictionary<string, int?>())
        {
            if (index is null)
            {
                continue;
            }

            if (!keys.Contains(key) || index < 0 || index >= headers.Count)
            {
                throw new DomainValidationException("mapping", ValidationCodes.Invalid, $"Unknown field or column: {key}.");
            }

            mapping[key] = index.Value;
        }

        if (mapping.Values.Distinct().Count() != mapping.Count)
        {
            throw new DomainValidationException("mapping", ValidationCodes.Duplicate, "A column is mapped to two fields.");
        }

        batch.SetMapping(ImportCells.Serialize(mapping));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(batch, await RowsAsync(batchId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates the ok rows and the possible duplicates the user listed, in one transaction: either every record of the
    /// file is created or none. The rows are checked again inside the lock, so a card added meanwhile is respected.
    /// </summary>
    public async Task<ImportBatchResponse> CommitAsync(ImportKind kind, Guid batchId, CommitImportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = RequireTenant();
        if (kind == ImportKind.Appointments)
        {
            return await CommitAppointmentsAsync(batchId, cancellationToken).ConfigureAwait(false);
        }

        var include = (request.IncludeRows ?? []).ToHashSet();
        var (batch, rows) = await locks.RunLockedAsync<(ImportBatch, List<ImportRow>)>(
            [LockKeys.Import(tenantId, KindName(kind))],
            async ct =>
            {
                var batch = await LoadAsync(kind, batchId, ct).ConfigureAwait(false);
                batch.EnsureDraft();
                var mapping = Mapping(batch);
                if (ImportFields.For(kind).FirstOrDefault(f => f.Required && !mapping.ContainsKey(f.Key)) is { } missing)
                {
                    throw new DomainValidationException("mapping", ValidationCodes.Required, $"Choose the column for {missing.Key}.");
                }

                var rows = await db.ImportRows.Where(r => r.BatchId == batchId).OrderBy(r => r.RowNumber).ToListAsync(ct).ConfigureAwait(false);
                var handler = await HandlerAsync(kind, ct).ConfigureAwait(false);
                var results = await handler.EvaluateAsync(rows, mapping, ct).ConfigureAwait(false);
                var created = 0;
                foreach (var result in results)
                {
                    var take = result.Status == ImportRowResult.Ok
                               || (result.Status == ImportRowResult.PossibleDuplicate && include.Contains(result.Row.RowNumber));
                    if (take)
                    {
                        var id = await handler.CreateAsync(result, ct).ConfigureAwait(false);
                        result.Row.Finish(ImportRowOutcome.Created, id, result.Fingerprint, null);
                        created++;
                        continue;
                    }

                    var (outcome, reason) = result.Status switch
                    {
                        ImportRowResult.Error => (ImportRowOutcome.Error, string.Join(';', result.Issues.Select(i => $"{i.Field}:{i.Code}"))),
                        ImportRowResult.Duplicate => (ImportRowOutcome.Duplicate, (string?)null),
                        ImportRowResult.AlreadyImported => (ImportRowOutcome.AlreadyImported, null),
                        _ => (ImportRowOutcome.SkippedPossibleDuplicate, null),
                    };
                    result.Row.Finish(outcome, result.DuplicateOfId, null, Truncate(reason));
                }

                batch.Commit(created, rows.Count - created, clock.GetUtcNow());
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                return (batch, rows);
            },
            cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(batch, rows, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Appointments (task 3.11): every row goes through the Booking Engine in its own locked transaction, so a row that
    /// became busy is reported and the others are still booked. The batch is marked first (row version), so two commits
    /// cannot run at once; an interrupted commit can be repeated and replays the rows already booked (idempotency keys).
    /// </summary>
    private async Task<ImportBatchResponse> CommitAppointmentsAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await LoadAsync(ImportKind.Appointments, batchId, cancellationToken).ConfigureAwait(false);
        var mapping = Mapping(batch);
        if (ImportFields.Appointments.FirstOrDefault(f => f.Required && !mapping.ContainsKey(f.Key)) is { } missing)
        {
            throw new DomainValidationException("mapping", ValidationCodes.Required, $"Choose the column for {missing.Key}.");
        }

        batch.StartCommit();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var rows = await RowsAsync(batchId, cancellationToken).ConfigureAwait(false);
        var handler = await AppointmentHandlerAsync(cancellationToken).ConfigureAwait(false);
        var results = await handler.EvaluateAsync(rows, mapping, forCommit: true, cancellationToken).ConfigureAwait(false);
        var outcomes = new Dictionary<int, (ImportRowOutcome Outcome, Guid? Id, string? Fingerprint, string? Reason)>();
        foreach (var result in results)
        {
            if (result.Status != ImportRowResult.Ok)
            {
                outcomes[result.Row.RowNumber] = NotCreated(result);
                continue;
            }

            try
            {
                var id = await handler.BookAsync(result, batchId, cancellationToken).ConfigureAwait(false);
                outcomes[result.Row.RowNumber] = (ImportRowOutcome.Created, id, result.Fingerprint, null);
            }
            catch (SlotUnavailableException ex)
            {
                outcomes[result.Row.RowNumber] = (ImportRowOutcome.Error, null, null, $"time:{ex.Reason}");
            }
            catch (DomainValidationException ex)
            {
                outcomes[result.Row.RowNumber] = (ImportRowOutcome.Error, null, null, $"{AppointmentImportHandler.FieldOf(ex.Field)}:{ex.Code}");
            }
        }

        // Each booking starts from a clean change tracker: load the batch again to record the outcomes.
        batch = await LoadAsync(ImportKind.Appointments, batchId, cancellationToken).ConfigureAwait(false);
        var tracked = await db.ImportRows.Where(r => r.BatchId == batchId).OrderBy(r => r.RowNumber).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in tracked)
        {
            var (outcome, id, fingerprint, reason) = outcomes[row.RowNumber];
            row.Finish(outcome, id, fingerprint, Truncate(reason));
        }

        var created = outcomes.Values.Count(o => o.Outcome == ImportRowOutcome.Created);
        batch.Commit(created, tracked.Count - created, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(batch, tracked, cancellationToken).ConfigureAwait(false);
    }

    private static (ImportRowOutcome Outcome, Guid? Id, string? Fingerprint, string? Reason) NotCreated(ImportRowResult result) =>
        result.Status switch
        {
            ImportRowResult.Error => (ImportRowOutcome.Error, null, null, string.Join(';', result.Issues.Select(i => $"{i.Field}:{i.Code}"))),
            ImportRowResult.Duplicate => (ImportRowOutcome.Duplicate, result.DuplicateOfId, null, null),
            ImportRowResult.AlreadyImported => (ImportRowOutcome.AlreadyImported, null, null, null),
            _ => (ImportRowOutcome.SkippedPossibleDuplicate, result.DuplicateOfId, null, null),
        };

    public async Task<ImportBatchResponse> DiscardAsync(ImportKind kind, Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await LoadAsync(kind, batchId, cancellationToken).ConfigureAwait(false);
        batch.Discard(clock.GetUtcNow());
        var rows = await db.ImportRows.Where(r => r.BatchId == batchId).OrderBy(r => r.RowNumber).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
        {
            row.Drop();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ResponseAsync(batch, rows, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ImportHistoryItem>> ListAsync(ImportKind kind, CancellationToken cancellationToken) =>
        await db.ImportBatches.AsNoTracking()
            .Where(b => b.Kind == kind)
            .OrderByDescending(b => b.CreatedAtUtc).ThenByDescending(b => b.Id)
            .Take(HistorySize)
            .Select(b => new ImportHistoryItem(
                b.Id, b.Kind.ToString(), b.FileName, b.Status.ToString(), b.CreatedAtUtc, b.FinishedAtUtc, b.RowCount, b.CreatedCount, b.SkippedCount))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    internal static string KindName(ImportKind kind) => kind switch
    {
        ImportKind.Patients => "patients",
        ImportKind.Services => "services",
        _ => "appointments",
    };

    private static string? Truncate(string? text) => text is { Length: > 100 } ? text[..100] : text;

    private static List<string> Headers(ImportBatch batch) => JsonSerializer.Deserialize<List<string>>(batch.HeadersJson) ?? [];

    private static Dictionary<string, int> Mapping(ImportBatch batch) =>
        JsonSerializer.Deserialize<Dictionary<string, int>>(batch.MappingJson) ?? [];

    private async Task<IImportRowHandler> HandlerAsync(ImportKind kind, CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        var (today, now) = await patients.TodayAsync(cancellationToken).ConfigureAwait(false);
        return kind == ImportKind.Patients
            ? new PatientImportHandler(db, counters, tenantId, today, now)
            : new ServiceImportHandler(db, tenantId, now);
    }

    private async Task<AppointmentImportHandler> AppointmentHandlerAsync(CancellationToken cancellationToken)
    {
        var (_, now) = await patients.TodayAsync(cancellationToken).ConfigureAwait(false);
        return new AppointmentImportHandler(db, booking, now);
    }

    private async Task<ImportBatch> LoadAsync(ImportKind kind, Guid batchId, CancellationToken cancellationToken) =>
        await db.ImportBatches.SingleOrDefaultAsync(b => b.Id == batchId && b.Kind == kind, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private Task<List<ImportRow>> RowsAsync(Guid batchId, CancellationToken cancellationToken) =>
        db.ImportRows.AsNoTracking().Where(r => r.BatchId == batchId).OrderBy(r => r.RowNumber).ToListAsync(cancellationToken);

    private async Task<ImportBatchResponse> ResponseAsync(ImportBatch batch, IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken)
    {
        var mapping = Mapping(batch);
        var sameFileBefore = await db.ImportBatches.AsNoTracking().AnyAsync(
            b => b.Id != batch.Id && b.Kind == batch.Kind && b.FileHash == batch.FileHash && b.Status == ImportStatus.Committed,
            cancellationToken).ConfigureAwait(false);

        IReadOnlyList<ImportRowResponse> responses;
        if (batch.Status == ImportStatus.Draft && batch.Kind == ImportKind.Appointments)
        {
            var handler = await AppointmentHandlerAsync(cancellationToken).ConfigureAwait(false);
            responses = [.. (await handler.EvaluateAsync(rows, mapping, forCommit: false, cancellationToken).ConfigureAwait(false)).Select(r => r.ToResponse())];
        }
        else if (batch.Status == ImportStatus.Draft)
        {
            var handler = await HandlerAsync(batch.Kind, cancellationToken).ConfigureAwait(false);
            responses = [.. (await handler.EvaluateAsync(rows, mapping, cancellationToken).ConfigureAwait(false)).Select(r => r.ToResponse())];
        }
        else
        {
            responses = [.. rows.Select(r => FinishedRow(r, batch.Status))];
        }

        var fields = ImportFields.For(batch.Kind).Select(f => new ImportFieldResponse(f.Key, f.Required)).ToList();
        return new ImportBatchResponse(
            batch.Id, batch.Kind.ToString(), batch.FileName, batch.Status.ToString(), batch.CreatedAtUtc, batch.FinishedAtUtc,
            Headers(batch), fields, mapping, sameFileBefore, Summarize(responses), responses);
    }

    private static ImportRowResponse FinishedRow(ImportRow row, ImportStatus batchStatus)
    {
        var status = row.Outcome switch
        {
            ImportRowOutcome.Created => "created",
            ImportRowOutcome.Error => ImportRowResult.Error,
            ImportRowOutcome.Duplicate => ImportRowResult.Duplicate,
            ImportRowOutcome.AlreadyImported => ImportRowResult.AlreadyImported,
            ImportRowOutcome.SkippedPossibleDuplicate => "skipped",
            _ => batchStatus == ImportStatus.Discarded ? "discarded" : "pending",
        };
        var issues = row.Outcome == ImportRowOutcome.Error && row.Reason is { } reason
            ? reason.Split(';').Select(p => p.Split(':')).Where(p => p.Length == 2).Select(p => new ImportRowIssue(p[0], p[1])).ToList()
            : [];
        return new ImportRowResponse(
            row.RowNumber, status, new Dictionary<string, string?>(), issues,
            row.Outcome == ImportRowOutcome.Created ? null : row.EntityId, null, null,
            row.Outcome == ImportRowOutcome.Created ? row.EntityId : null);
    }

    private static ImportSummary Summarize(IReadOnlyList<ImportRowResponse> rows)
    {
        int Count(string status) => rows.Count(r => r.Status == status);
        return new ImportSummary(
            rows.Count, Count(ImportRowResult.Ok), Count(ImportRowResult.Error), Count(ImportRowResult.Duplicate),
            Count(ImportRowResult.PossibleDuplicate), Count(ImportRowResult.AlreadyImported), Count("created"), Count("skipped"));
    }

    private Guid RequireTenant() => tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");
}
