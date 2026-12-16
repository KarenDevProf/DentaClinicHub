namespace DentaClinicHub.Application.DataImport;

/// <summary>Reads and writes .xlsx/.csv files (implemented in Infrastructure, task 3.10, ADR 0020).</summary>
public interface ISpreadsheetFiles
{
    /// <summary>
    /// Reads the first sheet: the first row is the header, every following non-blank row is data. Cells come as text
    /// (dates as yyyy-MM-dd, numbers in invariant culture). A broken file throws <c>DomainValidationException</c>.
    /// </summary>
    Task<SpreadsheetTable> ReadAsync(Stream content, SpreadsheetFormat format, CancellationToken cancellationToken);

    /// <summary>Writes a file with one header row (the template).</summary>
    Task WriteAsync(Stream target, SpreadsheetFormat format, IReadOnlyList<string> headers, CancellationToken cancellationToken);
}

public enum SpreadsheetFormat
{
    Xlsx = 1,
    Csv = 2,
}

/// <summary>A data row: its number as the spreadsheet shows it (header = 1) and the cell texts.</summary>
public sealed record SpreadsheetRow(int RowNumber, IReadOnlyList<string?> Cells);

public sealed record SpreadsheetTable(IReadOnlyList<string> Headers, IReadOnlyList<SpreadsheetRow> Rows);

/// <summary>A file to download.</summary>
public sealed record DownloadFile(byte[] Content, string ContentType, string FileName);
