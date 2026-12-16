using System.Globalization;
using System.Text;
using DentaClinicHub.Application.DataImport;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.DataImport;
using MiniExcelLibs;

namespace DentaClinicHub.Infrastructure.DataImport;

/// <summary>
/// .xlsx through MiniExcel (Apache-2.0, ADR 0020); .csv by a small RFC 4180 reader, because MiniExcel refuses rows
/// shorter than the header. CSV: UTF-8 (with or without BOM), or Windows-1251 when the bytes are not UTF-8 (Excel "CSV"
/// on a Russian Windows); the separator (; , or tab) is taken from the header line.
/// </summary>
internal sealed class SpreadsheetFiles : ISpreadsheetFiles
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    static SpreadsheetFiles() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public async Task<SpreadsheetTable> ReadAsync(Stream content, SpreadsheetFormat format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        buffer.Position = 0;

        List<List<string?>> lines;
        try
        {
            lines = format == SpreadsheetFormat.Xlsx
                ? [.. MiniExcel.Query(buffer, useHeaderRow: false, excelType: ExcelType.XLSX)
                    .Cast<IDictionary<string, object?>>()
                    .Select(r => r.Values.Select(Text).ToList())]
                : ReadCsv(buffer.ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not DomainValidationException)
        {
            throw new DomainValidationException("file", ValidationCodes.Invalid, "The file cannot be read as " + format + ".");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (lines.Count == 0)
        {
            throw new DomainValidationException("file", ValidationCodes.Required, "The file is empty.");
        }

        // Cells by column position (MiniExcel names columns A, B, ... in order).
        var width = lines.Max(l => l.FindLastIndex(c => c is not null) + 1);
        if (width > ImportBatch.MaxColumns)
        {
            throw new DomainValidationException("file", ValidationCodes.TooMany, $"Up to {ImportBatch.MaxColumns} columns.");
        }

        if (lines.Count - 1 > ImportBatch.MaxRows + 100)
        {
            // Do not keep a huge sheet in memory any longer than needed; the exact limit is checked by the service.
            throw new DomainValidationException("file", ValidationCodes.TooMany, $"Up to {ImportBatch.MaxRows} rows.");
        }

        var headers = Enumerable.Range(0, width).Select(i => i < lines[0].Count ? lines[0][i] ?? string.Empty : string.Empty).ToList();
        var rows = new List<SpreadsheetRow>();
        for (var i = 1; i < lines.Count; i++)
        {
            var cells = Enumerable.Range(0, width).Select(c => c < lines[i].Count ? lines[i][c] : null).ToList();
            if (cells.Any(c => c is not null))
            {
                rows.Add(new SpreadsheetRow(i + 1, cells));
            }
        }

        return new SpreadsheetTable(headers, rows);
    }

    public async Task WriteAsync(Stream target, SpreadsheetFormat format, IReadOnlyList<string> headers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(headers);
        if (format == SpreadsheetFormat.Xlsx)
        {
            var row = new Dictionary<string, object>();
            for (var i = 0; i < headers.Count; i++)
            {
                row[ColumnName(i)] = headers[i];
            }

            await MiniExcel.SaveAsAsync(target, new[] { row }, printHeader: false, excelType: ExcelType.XLSX, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // ";" is the list separator of Excel in hy/ru locales; the BOM makes Excel read UTF-8.
        var line = string.Join(';', headers.Select(h => "\"" + h.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"")) + "\r\n";
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(line)).ToArray();
        await target.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    internal static char DetectSeparator(string text)
    {
        var firstLine = text.Split('\n', 2)[0];
        var counts = new Dictionary<char, int> { [';'] = 0, [','] = 0, ['\t'] = 0 };
        var quoted = false;
        foreach (var c in firstLine)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && counts.TryGetValue(c, out var n))
            {
                counts[c] = n + 1;
            }
        }

        return counts.OrderByDescending(p => p.Value).ThenBy(p => p.Key == ',' ? 0 : 1).First() is { Value: > 0 } best ? best.Key : ',';
    }

    internal static Encoding DetectEncoding(byte[] bytes)
    {
        try
        {
            StrictUtf8.GetString(bytes);
            return Encoding.UTF8;
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1251);
        }
    }

    /// <summary>
    /// RFC 4180 CSV: quoted fields may hold the separator, quotes ("") and line breaks; rows may have fewer cells than
    /// the header (old exports often drop trailing empty cells).
    /// </summary>
    internal static List<List<string?>> ReadCsv(byte[] bytes)
    {
        var text = DetectEncoding(bytes).GetString(bytes).TrimStart('\uFEFF');
        var separator = DetectSeparator(text);
        var lines = new List<List<string?>>();
        var line = new List<string?>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == separator)
            {
                line.Add(Text(cell.ToString()));
                cell.Clear();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                line.Add(Text(cell.ToString()));
                cell.Clear();
                lines.Add(line);
                line = [];
            }
            else
            {
                cell.Append(c);
            }
        }

        if (cell.Length > 0 || line.Count > 0)
        {
            line.Add(Text(cell.ToString()));
            lines.Add(line);
        }

        return lines;
    }

    private static string? Text(object? value)
    {
        var text = value switch
        {
            null => null,
            DateTime d when d.TimeOfDay == TimeSpan.Zero => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            double n => n.ToString("R", CultureInfo.InvariantCulture),
            decimal n => n.ToString(CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static string ColumnName(int index)
    {
        var name = string.Empty;
        for (var i = index + 1; i > 0; i = (i - 1) / 26)
        {
            name = (char)('A' + ((i - 1) % 26)) + name;
        }

        return name;
    }
}
