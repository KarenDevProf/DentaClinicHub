using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DentaClinicHub.Domain.DataImport;

namespace DentaClinicHub.Application.DataImport;

internal static class ImportCells
{
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value);

    public static List<string?> Cells(ImportRow row) =>
        row.CellsJson is null ? [] : JsonSerializer.Deserialize<List<string?>>(row.CellsJson) ?? [];

    /// <summary>The mapped cell texts of a row, trimmed; empty cells are null.</summary>
    public static Dictionary<string, string?> Values(ImportRow row, IReadOnlyList<ImportField> fields, IReadOnlyDictionary<string, int> mapping)
    {
        var cells = Cells(row);
        var values = new Dictionary<string, string?>();
        foreach (var field in fields)
        {
            if (mapping.TryGetValue(field.Key, out var index))
            {
                var text = index < cells.Count ? cells[index]?.Trim() : null;
                values[field.Key] = string.IsNullOrEmpty(text) ? null : text;
            }
        }

        return values;
    }

    public static string? Value(IReadOnlyDictionary<string, string?> values, string key) =>
        values.TryGetValue(key, out var value) ? value : null;

    public static string Fingerprint(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
