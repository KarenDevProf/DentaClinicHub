using System.Text;
using DentaClinicHub.Application.DataImport;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Infrastructure.DataImport;

namespace DentaClinicHub.IntegrationTests.DataImport;

/// <summary>Task 3.10: reading cell texts and files, without a database.</summary>
public sealed class ImportParsingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("1985-03-15", "1985-03-15")]
    [InlineData("15.03.1985", "1985-03-15")]
    [InlineData("5.3.1985", "1985-03-05")]
    [InlineData("15/03/1985", "1985-03-15")]
    [InlineData("31121", "1985-03-15")] // Excel serial number
    [InlineData("1985-03-15 00:00:00", "1985-03-15")]
    public void Dates_are_read_in_common_forms(string text, string expected)
    {
        Assert.True(ImportValues.TryDate(text, out var date));
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), date);
    }

    [Theory]
    [InlineData("9:30", "09:30")]
    [InlineData("09:30:00", "09:30")]
    [InlineData("14.05", "14:05")]
    [InlineData("1899-12-30 09:30:00", "09:30")]
    [InlineData("0.395833333", "09:30")] // Excel day fraction
    public void Times_are_read_in_common_forms(string text, string expected)
    {
        Assert.True(ImportValues.TryTime(text, out var time));
        Assert.Equal(TimeOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), time);
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("morning")]
    [InlineData("1.5")]
    public void Unclear_times_are_refused(string text) => Assert.False(ImportValues.TryTime(text, out _));

    [Theory]
    [InlineData("31.02.1990")]
    [InlineData("03/15/1985")]
    [InlineData("yesterday")]
    [InlineData("12.5")]
    public void Unclear_dates_are_refused(string text) => Assert.False(ImportValues.TryDate(text, out _));

    [Theory]
    [InlineData("15000", 15000)]
    [InlineData("15 000", 15000)]
    [InlineData("15 000 ֏", 15000)]
    [InlineData("15,000", 15000)]
    [InlineData("15.000", 15000)]
    [InlineData("1,250,000 AMD", 1250000)]
    [InlineData("15000.00", 15000)]
    [InlineData("15000 դր.", 15000)]
    public void Prices_are_read_in_whole_drams(string text, int expected)
    {
        Assert.True(ImportValues.TryAmount(text, out var amount));
        Assert.Equal(expected, amount);
    }

    [Theory]
    [InlineData("12,5")]
    [InlineData("15000.50")]
    [InlineData("about 100")]
    [InlineData("-100")]
    public void Unclear_prices_are_refused(string text) => Assert.False(ImportValues.TryAmount(text, out _));

    [Theory]
    [InlineData("Ж", Gender.Female)]
    [InlineData("կին", Gender.Female)]
    [InlineData("F", Gender.Female)]
    [InlineData("муж.", Gender.Male)]
    [InlineData("արական", Gender.Male)]
    [InlineData("male", Gender.Male)]
    public void Genders_are_read_in_three_languages(string text, Gender expected)
    {
        Assert.True(ImportValues.TryGender(text, out var gender));
        Assert.Equal(expected, gender);
    }

    [Fact]
    public void Languages_default_to_armenian()
    {
        Assert.True(ImportValues.TryLanguage(null, out var none));
        Assert.Equal("hy-AM", none);
        Assert.True(ImportValues.TryLanguage("русский", out var ru));
        Assert.Equal("ru-RU", ru);
        Assert.False(ImportValues.TryLanguage("fr", out _));
    }

    [Fact]
    public void Headers_are_matched_in_any_language_and_each_column_is_used_once()
    {
        var mapping = ImportFields.AutoMap(ImportKind.Patients, ["  ԱԶԳԱՆՈՒՆ * ", "Name", "Дата рождения", "Notes", "E-mail", "Имя"]);

        Assert.Equal(new Dictionary<string, int> { ["lastName"] = 0, ["firstName"] = 1, ["dateOfBirth"] = 2, ["email"] = 4 }, mapping);
        Assert.Equal(
            new Dictionary<string, int> { ["category"] = 0, ["name"] = 1, ["durationMinutes"] = 2, ["price"] = 3 },
            ImportFields.AutoMap(ImportKind.Services, ImportFields.TemplateHeaders(ImportKind.Services, "hy").Take(4).ToList()));
    }

    [Theory]
    [InlineData("a;b;c\n1;2;3", ';')]
    [InlineData("a,b,c\n1,2,3", ',')]
    [InlineData("a\tb\tc", '\t')]
    [InlineData("\"x;y\",b,c", ',')]
    [InlineData("single", ',')]
    public void Csv_separator_comes_from_the_header_line(string text, char expected) =>
        Assert.Equal(expected, SpreadsheetFiles.DetectSeparator(text));

    [Fact]
    public async Task Csv_in_windows_1251_and_blank_rows_are_read()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding(1251).GetBytes("Фамилия;Имя\r\nИванова;Мария\r\n;\r\nПетров;Пётр\r\n");

        var table = await new SpreadsheetFiles().ReadAsync(new MemoryStream(bytes), SpreadsheetFormat.Csv, Ct);

        Assert.Equal(["Фамилия", "Имя"], table.Headers);
        Assert.Equal([(2, "Иванова"), (4, "Петров")], table.Rows.Select(r => (r.RowNumber, r.Cells[0])));
    }

    [Fact]
    public async Task Xlsx_template_reads_back_as_headers_only()
    {
        var files = new SpreadsheetFiles();
        using var file = new MemoryStream();
        await files.WriteAsync(file, SpreadsheetFormat.Xlsx, ImportFields.TemplateHeaders(ImportKind.Patients, "hy"), Ct);
        file.Position = 0;

        var table = await files.ReadAsync(file, SpreadsheetFormat.Xlsx, Ct);

        Assert.Equal(ImportFields.TemplateHeaders(ImportKind.Patients, "hy"), table.Headers);
        Assert.Empty(table.Rows);
    }

    [Fact]
    public void Csv_rows_may_be_short_and_quoted_cells_may_hold_separators_and_line_breaks()
    {
        var lines = SpreadsheetFiles.ReadCsv(Encoding.UTF8.GetBytes("a,b,c\r\n1,2\r\n\"x, \"\"y\"\"\",\"two\nlines\",3,4"));

        Assert.Equal(3, lines.Count);
        Assert.Equal(["1", "2"], lines[1]);
        Assert.Equal(["x, \"y\"", "two\nlines", "3", "4"], lines[2]);
    }

    [Fact]
    public async Task Too_many_columns_are_refused()
    {
        var header = string.Join(',', Enumerable.Range(1, ImportBatch.MaxColumns + 1).Select(i => $"c{i}"));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            new SpreadsheetFiles().ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(header + "\n1,2\n")), SpreadsheetFormat.Csv, Ct));

        Assert.Equal(ValidationCodes.TooMany, ex.Code);
    }
}
