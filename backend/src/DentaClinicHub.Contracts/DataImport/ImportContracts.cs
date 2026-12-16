namespace DentaClinicHub.Contracts.DataImport;

/// <summary>A field the file can fill. <c>Required</c> fields must be mapped to a column.</summary>
public sealed record ImportFieldResponse(string Key, bool Required);

/// <summary>A problem of one cell: the field and a validation code (the UI translates it).</summary>
public sealed record ImportRowIssue(string Field, string Code);

/// <summary>
/// A row of the file. Draft: <c>Status</c> is ok, error, duplicate, possibleDuplicate or alreadyImported, and
/// <c>Values</c> holds the mapped cell texts. Finished: created, error, duplicate, alreadyImported or skipped, and the
/// cell values are no longer kept.
/// </summary>
public sealed record ImportRowResponse(
    int RowNumber,
    string Status,
    IReadOnlyDictionary<string, string?> Values,
    IReadOnlyList<ImportRowIssue> Issues,
    Guid? DuplicateOfId,
    string? DuplicateOfLabel,
    int? DuplicateOfRow,
    Guid? EntityId);

public sealed record ImportSummary(
    int Total,
    int Ok,
    int Errors,
    int Duplicates,
    int PossibleDuplicates,
    int AlreadyImported,
    int Created,
    int Skipped);

public sealed record ImportBatchResponse(
    Guid Id,
    string Kind,
    string FileName,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? FinishedAtUtc,
    IReadOnlyList<string> Headers,
    IReadOnlyList<ImportFieldResponse> Fields,
    IReadOnlyDictionary<string, int> Mapping,
    bool SameFileImportedBefore,
    ImportSummary Summary,
    IReadOnlyList<ImportRowResponse> Rows);

/// <summary>Field key → zero-based column index; a missing or null value leaves the field empty.</summary>
public sealed record SaveImportMappingRequest(IReadOnlyDictionary<string, int?> Mapping);

/// <summary>Rows marked possibleDuplicate are imported only when listed here (the receptionist decided).</summary>
public sealed record CommitImportRequest(IReadOnlyList<int>? IncludeRows);

public sealed record ImportHistoryItem(
    Guid Id,
    string Kind,
    string FileName,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? FinishedAtUtc,
    int RowCount,
    int CreatedCount,
    int SkippedCount);
