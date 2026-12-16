using DentaClinicHub.Contracts.DataImport;
using DentaClinicHub.Domain.DataImport;

namespace DentaClinicHub.Application.DataImport;

/// <summary>What a draft row would become: its status, problems, duplicate hint and the plan to create it.</summary>
internal sealed class ImportRowResult(ImportRow row, IReadOnlyDictionary<string, string?> values)
{
    public const string Ok = "ok";
    public const string Error = "error";
    public const string Duplicate = "duplicate";
    public const string PossibleDuplicate = "possibleDuplicate";
    public const string AlreadyImported = "alreadyImported";

    public ImportRow Row { get; } = row;

    public IReadOnlyDictionary<string, string?> Values { get; } = values;

    public List<ImportRowIssue> Issues { get; } = [];

    public string Status { get; set; } = Ok;

    public Guid? DuplicateOfId { get; set; }

    public string? DuplicateOfLabel { get; set; }

    public int? DuplicateOfRow { get; set; }

    public string? Fingerprint { get; set; }

    /// <summary>The validated values to create the patient or service from.</summary>
    public object? Plan { get; set; }

    public void AddIssue(string field, string? code)
    {
        if (Issues.All(i => i.Field != field))
        {
            Issues.Add(new ImportRowIssue(field, code ?? Domain.ValidationCodes.Invalid));
        }
    }

    public void MarkDuplicate(string status, Guid? id, string? label, int? row)
    {
        Status = status;
        DuplicateOfId = id;
        DuplicateOfLabel = label;
        DuplicateOfRow = row;
    }

    public ImportRowResponse ToResponse() =>
        new(Row.RowNumber, Status, Values, Issues, DuplicateOfId, DuplicateOfLabel, DuplicateOfRow, null);
}

/// <summary>Checks the rows of one kind against the clinic's data and creates the records on commit.</summary>
internal interface IImportRowHandler
{
    Task<IReadOnlyList<ImportRowResult>> EvaluateAsync(IReadOnlyList<ImportRow> rows, IReadOnlyDictionary<string, int> mapping, CancellationToken cancellationToken);

    /// <summary>Adds the record of an evaluated row to the context (no save) and returns its id.</summary>
    Task<Guid> CreateAsync(ImportRowResult row, CancellationToken cancellationToken);
}
