using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using DentaClinicHub.Contracts.Catalog;
using DentaClinicHub.Contracts.DataImport;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using MiniExcelLibs;

namespace DentaClinicHub.IntegrationTests.DataImport;

/// <summary>Task 3.10: import of patients and of the price list from Excel/CSV.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class ImportApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    // Fictional people only. Row 3 is the fixture's card (Anna Petrosyan, 1990-05-01, +374 10 111111).
    private const string PatientsCsv = """
        Фамилия;Имя;Дата рождения;Пол;Телефон
        Սարգսյան;Արմեն;15.03.1985;м;+374 91 000001
        Petrosyan;Anna;1990-05-01;ж;
        Petrosyan;Hayk;;м;+374 10 111111
        ;NoLastName;;;
        Sargsyan;Armen;1985-03-15;;
        Ivanova;Maria;31.02.1990;;
        """;

    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path, Guid? tenant = null) => new($"/api/v1/tenants/{tenant ?? _data.TenantA}{path}", UriKind.Relative);

    [Fact]
    public async Task Templates_have_the_field_headers_in_the_chosen_language()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var csv = await owner.GetAsync(Url("/imports/patients/template?format=csv&language=ru"), Ct);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var text = Encoding.UTF8.GetString(await csv.Content.ReadAsByteArrayAsync(Ct)).TrimStart('﻿');
        Assert.StartsWith("\"Фамилия *\";\"Имя *\";\"Отчество\"", text, StringComparison.Ordinal);

        var xlsx = await owner.GetAsync(Url("/imports/services/template?language=en"), Ct);
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        await using var stream = new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync(Ct));
        var header = (IDictionary<string, object?>)MiniExcel.Query(stream, useHeaderRow: false, excelType: ExcelType.XLSX).First();
        Assert.Equal(["Category *", "Service *", "Duration (min) *", "Price (AMD)"], header.Values.Take(4).Select(v => v?.ToString()));

        // The template itself has no data rows.
        var empty = await UploadAsync(owner, "patients", "template.csv", await csv.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }

    [Fact]
    public async Task Patient_import_previews_without_creating_then_commits_and_a_second_upload_creates_nothing()
    {
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        var before = await PatientCountAsync();

        var preview = await UploadOkAsync(reception, "patients", "old-list.csv", Encoding.UTF8.GetBytes(PatientsCsv));
        Assert.Equal("Draft", preview.Status);
        Assert.Equal(["Фамилия", "Имя", "Дата рождения", "Пол", "Телефон"], preview.Headers);
        Assert.Equal(new Dictionary<string, int> { ["lastName"] = 0, ["firstName"] = 1, ["dateOfBirth"] = 2, ["gender"] = 3, ["phone"] = 4 }, preview.Mapping);
        Assert.False(preview.SameFileImportedBefore);
        Assert.Equal(
            [(2, "ok"), (3, "duplicate"), (4, "possibleDuplicate"), (5, "error"), (6, "duplicate"), (7, "error")],
            preview.Rows.Select(r => (r.RowNumber, r.Status)));
        Assert.Contains("Petrosyan Anna", preview.Rows[1].DuplicateOfLabel, StringComparison.Ordinal);
        Assert.Contains("Petrosyan Anna", preview.Rows[2].DuplicateOfLabel, StringComparison.Ordinal);
        Assert.Equal(new ImportRowIssue("lastName", "required"), Assert.Single(preview.Rows[3].Issues));
        Assert.Equal(2, preview.Rows[4].DuplicateOfRow); // Sargsyan Armen = Սարգսյան Արմեն, same birth date
        Assert.Equal(new ImportRowIssue("dateOfBirth", "invalid"), Assert.Single(preview.Rows[5].Issues));
        Assert.Equal("15.03.1985", preview.Rows[0].Values["dateOfBirth"]);
        Assert.Equal(new ImportSummary(6, 1, 2, 2, 1, 0, 0, 0), preview.Summary);

        // Nothing reaches the patient list before commit.
        Assert.Equal(before, await PatientCountAsync());

        // The possible duplicate (same phone, another person of the family) is imported only when ticked.
        var committed = await PostOkAsync(reception, $"/imports/patients/{preview.Id}/commit", new CommitImportRequest([4]));
        Assert.Equal("Committed", committed.Status);
        Assert.Equal(["created", "duplicate", "created", "error", "duplicate", "error"], committed.Rows.Select(r => r.Status));
        Assert.All(committed.Rows, r => Assert.Empty(r.Values));
        Assert.Equal(before + 2, await PatientCountAsync());
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            var armen = await db.Patients.SingleAsync(p => p.Id == committed.Rows[0].EntityId, Ct);
            Assert.Equal(("Սարգսյան", new DateOnly(1985, 3, 15), "+37491000001"), (armen.LastName, armen.DateOfBirth!.Value, armen.Phone));
            Assert.All(await db.ImportRows.Where(r => r.BatchId == preview.Id).ToListAsync(Ct), r => Assert.Null(r.CellsJson));
            Assert.True(await db.AuditLog.AnyAsync(a => a.EntityType == nameof(ImportBatch) && a.EntityId == preview.Id.ToString(), Ct));
        }

        // The same file again: recognized, and every row that was created is "already imported".
        var again = await UploadOkAsync(reception, "patients", "old-list (copy).csv", Encoding.UTF8.GetBytes(PatientsCsv));
        Assert.True(again.SameFileImportedBefore);
        Assert.Equal("alreadyImported", again.Rows[0].Status);
        Assert.Equal("alreadyImported", again.Rows[2].Status);
        var second = await PostOkAsync(reception, $"/imports/patients/{again.Id}/commit", new CommitImportRequest([2, 3, 4, 5, 6, 7]));
        Assert.Equal(0, second.Summary.Created);
        Assert.Equal(before + 2, await PatientCountAsync());

        // A finished import cannot be committed again.
        var twice = await reception.PostAsJsonAsync(Url($"/imports/patients/{preview.Id}/commit"), new CommitImportRequest(null), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);

        var history = await reception.GetFromJsonAsync<List<ImportHistoryItem>>(Url("/imports/patients"), Ct);
        Assert.Equal([again.Id, preview.Id], history!.Take(2).Select(h => h.Id));
        Assert.Equal((2, 4), (history![1].CreatedCount, history![1].SkippedCount));
    }

    [Fact]
    public async Task Unknown_headers_need_a_mapping_before_commit()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var draft = await UploadOkAsync(owner, "patients", "export.csv", Encoding.UTF8.GetBytes("Col1,Col2,Col3\nDoe,Jane,x\nRoe,Richard,y\n"));
        Assert.Empty(draft.Mapping);
        Assert.All(draft.Rows, r => Assert.Equal("error", r.Status));

        var refused = await owner.PostAsJsonAsync(Url($"/imports/patients/{draft.Id}/commit"), new CommitImportRequest(null), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var twice = await owner.PutAsJsonAsync(
            Url($"/imports/patients/{draft.Id}/mapping"), new SaveImportMappingRequest(new Dictionary<string, int?> { ["lastName"] = 0, ["firstName"] = 0 }), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);
        var outside = await owner.PutAsJsonAsync(
            Url($"/imports/patients/{draft.Id}/mapping"), new SaveImportMappingRequest(new Dictionary<string, int?> { ["lastName"] = 9 }), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);

        var mapped = await (await owner.PutAsJsonAsync(
                Url($"/imports/patients/{draft.Id}/mapping"),
                new SaveImportMappingRequest(new Dictionary<string, int?> { ["lastName"] = 0, ["firstName"] = 1, ["address"] = null }), Ct))
            .Content.ReadFromJsonAsync<ImportBatchResponse>(Ct);
        Assert.All(mapped!.Rows, r => Assert.Equal("ok", r.Status));
        Assert.Equal(["lastName", "firstName"], mapped.Rows[0].Values.Keys);

        var committed = await PostOkAsync(owner, $"/imports/patients/{draft.Id}/commit", new CommitImportRequest(null));
        Assert.Equal(2, committed.Summary.Created);
    }

    [Fact]
    public async Task Discarded_import_creates_nothing_and_keeps_no_cells()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var before = await PatientCountAsync();
        var draft = await UploadOkAsync(owner, "patients", "list.csv", Encoding.UTF8.GetBytes("Last name,First name\nDoe,Jane\n"));

        var discarded = await (await owner.DeleteAsync(Url($"/imports/patients/{draft.Id}"), Ct)).Content.ReadFromJsonAsync<ImportBatchResponse>(Ct);
        Assert.Equal("Discarded", discarded!.Status);
        var commit = await owner.PostAsJsonAsync(Url($"/imports/patients/{draft.Id}/commit"), new CommitImportRequest(null), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, commit.StatusCode);
        Assert.Equal(before, await PatientCountAsync());
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        Assert.Null((await db.ImportRows.SingleAsync(r => r.BatchId == draft.Id, Ct)).CellsJson);
    }

    [Fact]
    public async Task Price_list_from_excel_creates_services_prices_and_new_categories_once()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var rows = new List<Dictionary<string, object?>>
        {
            Row("Категория", "Услуга", "Длительность (мин)", "Цена (֏)", "Повторный визит (мес)"),
            Row("Терапия", "Composite filling, 1 surface", 30d, "15 000", 6d),
            Row("Կոսմետիկ", "Whitening", 60d, 80000d, null),
            Row("Կոսմետիկ", "Whitening, second jaw", 45d, null, null),
            Row("Therapy", "Filling", 60d, 10000d, null),
            Row("Therapy", "composite filling, 1 SURFACE", 30d, 1d, null),
            Row("Therapy", "Bad duration", 7d, 1d, null),
            Row("Therapy", "Bad price", 30d, "12,5", null),
        };
        var file = new MemoryStream();
        await MiniExcel.SaveAsAsync(file, rows, printHeader: false, excelType: ExcelType.XLSX, cancellationToken: Ct);

        var preview = await UploadOkAsync(owner, "services", "prices.xlsx", file.ToArray());
        Assert.Equal(
            ["ok", "ok", "ok", "duplicate", "duplicate", "error", "error"],
            preview.Rows.Select(r => r.Status));
        Assert.Equal(new ImportRowIssue("durationMinutes", "invalid"), Assert.Single(preview.Rows[5].Issues));
        Assert.Equal(new ImportRowIssue("price", "invalid"), Assert.Single(preview.Rows[6].Issues));
        Assert.Equal(2, preview.Rows[4].DuplicateOfRow);

        // A receptionist may import patients but not the price list.
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/imports/services/{preview.Id}"), Ct)).StatusCode);

        var committed = await PostOkAsync(owner, $"/imports/services/{preview.Id}/commit", new CommitImportRequest(null));
        Assert.Equal(3, committed.Summary.Created);

        var services = (await owner.GetFromJsonAsync<List<ServiceResponse>>(Url("/services"), Ct))!;
        var filling = services.Single(s => s.Name == "Composite filling, 1 surface");
        Assert.Equal((30, 15000m, 6), (filling.DurationMinutes, filling.Price, filling.RecallIntervalMonths));
        var categories = await owner.GetFromJsonAsync<List<CategoryResponse>>(Url("/service-categories"), Ct);
        var own = Assert.Single(categories!, c => c.Name == "Կոսմետիկ");
        Assert.Equal(2, services.Count(s => s.CategoryId == own.Id));
        Assert.Null(services.Single(s => s.Name == "Whitening, second jaw").Price);
        Assert.Equal(filling.CategoryId, categories!.Single(c => c.Code == "Therapy").Id);

        static Dictionary<string, object?> Row(params object?[] cells) =>
            cells.Select((c, i) => (Key: ((char)('A' + i)).ToString(), Value: c)).ToDictionary(p => p.Key, p => p.Value);
    }

    [Fact]
    public async Task Import_of_another_clinic_is_not_found()
    {
        Guid batchB;
        await using (var scope = _data.CreateScope(_data.TenantB, out var db))
        {
            batchB = await db.ImportBatches.Select(b => b.Id).SingleAsync(Ct);
        }

        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(Url($"/imports/patients/{batchB}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync(Url($"/imports/patients/{batchB}/commit"), new CommitImportRequest(null), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.DeleteAsync(Url($"/imports/patients/{batchB}"), Ct)).StatusCode);

        // A patient batch is not reachable as a services batch either.
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            var batchA = await db.ImportBatches.Select(b => b.Id).FirstAsync(Ct);
            Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(Url($"/imports/services/{batchA}"), Ct)).StatusCode);
        }
    }

    [Theory]
    [InlineData("list.xls", "a,b\n1,2\n")]
    [InlineData("list.csv", "")]
    [InlineData("broken.xlsx", "not a zip")]
    public async Task Unsupported_or_broken_files_are_refused(string fileName, string content)
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        var response = await UploadAsync(owner, "patients", fileName, Encoding.UTF8.GetBytes(content));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<int> PatientCountAsync()
    {
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        return await db.Patients.CountAsync(Ct);
    }

    private async Task<HttpResponseMessage> UploadAsync(HttpClient client, string kind, string fileName, byte[] content)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        return await client.PostAsync(Url($"/imports/{kind}"), form, Ct);
    }

    private async Task<ImportBatchResponse> UploadOkAsync(HttpClient client, string kind, string fileName, byte[] content)
    {
        var response = await UploadAsync(client, kind, fileName, content);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ImportBatchResponse>(Ct))!;
    }

    private async Task<ImportBatchResponse> PostOkAsync<T>(HttpClient client, string path, T body)
    {
        var response = await client.PostAsJsonAsync(Url(path), body, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ImportBatchResponse>(Ct))!;
    }
}
