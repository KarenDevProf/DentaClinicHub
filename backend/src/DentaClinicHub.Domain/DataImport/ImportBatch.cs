using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.DataImport;

/// <summary>
/// One uploaded Excel/CSV file (v2.1 §4, task 3.10). Until <see cref="Commit"/> nothing is written to the clinic's
/// real data: the rows wait here, the user maps columns and sees the preview. Committing creates everything in one
/// transaction; discarding drops the rows. In both cases the raw cell values are removed afterwards (data minimization),
/// only row outcomes, created ids and fingerprints stay for the history and for "already imported" checks.
/// </summary>
public sealed class ImportBatch : Entity, ITenantOwned, IAuditable
{
    public const int FileNameMaxLength = 200;
    public const int MaxRows = 2000;

    /// <summary>Each appointment row is checked by the Booking Engine on every preview, so the files are smaller.</summary>
    public const int MaxAppointmentRows = 500;
    public const int MaxColumns = 40;

    private ImportBatch()
    {
        FileName = string.Empty;
        FileHash = string.Empty;
        HeadersJson = "[]";
        MappingJson = "{}";
    }

    public ImportBatch(Guid tenantId, ImportKind kind, string fileName, string fileHash, string headersJson, string mappingJson, int rowCount, Guid? userId, DateTimeOffset nowUtc)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new DomainValidationException("kind", ValidationCodes.Invalid, "Unknown import kind.");
        }

        TenantId = tenantId;
        Kind = kind;
        // Browsers may send the client's path (Windows or Unix); only the name is kept.
        FileName = FieldRules.Required("file", fileName?.Split('/', '\\')[^1], FileNameMaxLength);
        FileHash = fileHash;
        HeadersJson = headersJson;
        MappingJson = mappingJson;
        RowCount = rowCount;
        Status = ImportStatus.Draft;
        CreatedByUserId = userId;
        CreatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public ImportKind Kind { get; private set; }

    public string FileName { get; private set; }

    /// <summary>SHA-256 of the file, hex. The same file imported before is pointed out to the user.</summary>
    public string FileHash { get; private set; }

    /// <summary>Column headers of the file, JSON array of strings.</summary>
    public string HeadersJson { get; private set; }

    /// <summary>Field → column index, JSON object.</summary>
    public string MappingJson { get; private set; }

    public int RowCount { get; private set; }

    public ImportStatus Status { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? FinishedAtUtc { get; private set; }

    public int CreatedCount { get; private set; }

    public int SkippedCount { get; private set; }

    public static int MaxRowsFor(ImportKind kind) => kind == ImportKind.Appointments ? MaxAppointmentRows : MaxRows;

    public void SetMapping(string mappingJson)
    {
        EnsureDraft();
        MappingJson = mappingJson;
    }

    /// <summary>
    /// Appointments are booked one by one through the Booking Engine (each in its own transaction), so their commit is
    /// marked first: a second commit then fails on the row version, and an interrupted one can be run again.
    /// </summary>
    public void StartCommit()
    {
        if (Status is not (ImportStatus.Draft or ImportStatus.Committing))
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The import is already finished.");
        }

        Status = ImportStatus.Committing;
    }

    public void Commit(int created, int skipped, DateTimeOffset nowUtc)
    {
        if (Status != ImportStatus.Committing)
        {
            EnsureDraft();
        }

        Status = ImportStatus.Committed;
        CreatedCount = created;
        SkippedCount = skipped;
        FinishedAtUtc = nowUtc;
    }

    public void Discard(DateTimeOffset nowUtc)
    {
        EnsureDraft();
        Status = ImportStatus.Discarded;
        FinishedAtUtc = nowUtc;
    }

    public void EnsureDraft()
    {
        if (Status != ImportStatus.Draft)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The import is already finished.");
        }
    }
}

/// <summary>A data row of the file (row 1 is the header). Cells are kept only while the batch is a draft.</summary>
public sealed class ImportRow : ITenantOwned
{
    private ImportRow()
    {
    }

    public ImportRow(Guid tenantId, Guid batchId, int rowNumber, string cellsJson)
    {
        TenantId = tenantId;
        BatchId = batchId;
        RowNumber = rowNumber;
        CellsJson = cellsJson;
        Outcome = ImportRowOutcome.Pending;
    }

    public Guid TenantId { get; private set; }

    public Guid BatchId { get; private set; }

    /// <summary>Row number as the spreadsheet shows it (the header is row 1).</summary>
    public int RowNumber { get; private set; }

    /// <summary>JSON array of the row's cell texts; null once the batch is finished.</summary>
    public string? CellsJson { get; private set; }

    public ImportRowOutcome Outcome { get; private set; }

    /// <summary>The patient or service created from this row.</summary>
    public Guid? EntityId { get; private set; }

    /// <summary>SHA-256 of the row's normalized key values: the same row in a later file is "already imported".</summary>
    public string? Fingerprint { get; private set; }

    /// <summary>Why the row was not imported: a validation code or a duplicate reason.</summary>
    public string? Reason { get; private set; }

    public void Finish(ImportRowOutcome outcome, Guid? entityId, string? fingerprint, string? reason)
    {
        Outcome = outcome;
        EntityId = entityId;
        Fingerprint = fingerprint;
        Reason = reason;
        CellsJson = null;
    }

    public void Drop() => CellsJson = null;
}

public enum ImportKind
{
    Patients = 1,
    Services = 2,
    Appointments = 3,
}

public enum ImportStatus
{
    Draft = 1,
    Committed = 2,
    Discarded = 3,

    /// <summary>Appointments being booked (see <see cref="ImportBatch.StartCommit"/>).</summary>
    Committing = 4,
}

public enum ImportRowOutcome
{
    Pending = 0,
    Created = 1,
    Error = 2,
    Duplicate = 3,
    AlreadyImported = 4,
    SkippedPossibleDuplicate = 5,
}
