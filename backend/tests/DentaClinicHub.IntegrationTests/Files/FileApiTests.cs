using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DentaClinicHub.Application.Files;
using DentaClinicHub.Application.Platform;
using DentaClinicHub.Contracts.Files;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DentaClinicHub.IntegrationTests.Files;

/// <summary>Task 4.6: medical files and the clinic logo — checks on upload, virus check before any download, rights, audit.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class FileApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 1, 2, 3];
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj << >> endobj\n%%EOF");

    private readonly TwoClinicsDatabase _data = new(sql);
    private Guid _patient;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _data.InitializeAsync();
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        _patient = await db.Patients.Where(p => p.FirstName == "Anna").Select(p => p.Id).SingleAsync(Ct);
    }

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private Uri Url(string path) => new($"/api/v1/tenants/{_data.TenantA}{path}", UriKind.Relative);

    private static MultipartFormDataContent Form(byte[] content, string fileName, string category = "Photo", int? tooth = null, Guid? encounterId = null,
        string? description = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream"); // the browser's claim is ignored
        form.Add(file, "file", fileName);
        form.Add(new StringContent(category), "category");
        if (tooth is { } t)
        {
            form.Add(new StringContent(t.ToString(System.Globalization.CultureInfo.InvariantCulture)), "tooth");
        }

        if (encounterId is { } e)
        {
            form.Add(new StringContent(e.ToString()), "encounterId");
        }

        if (description is not null)
        {
            form.Add(new StringContent(description), "description");
        }

        return form;
    }

    private async Task<PatientFileDto> UploadAsync(HttpClient client, MultipartFormDataContent form)
    {
        var response = await client.PostAsync(Url($"/patients/{_patient}/files"), form, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PatientFileDto>(Ct))!;
    }

    private static async Task<JsonElement> ProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        var response = await request;
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    /// <summary>What the Worker does for each pending upload.</summary>
    private async Task ScanPendingAsync()
    {
        List<OutboxEnvelope> messages;
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            messages = await db.OutboxMessages.Where(m => m.Type == FileUploadedEvent.Type)
                .Select(m => new OutboxEnvelope(m.Id, m.TenantId, m.Type, m.Payload, m.OccurredAtUtc, 1)).ToListAsync(Ct);
        }

        foreach (var message in messages)
        {
            await using var scope = _data.CreateScope(message.TenantId, out _);
            var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().OfType<FileScanHandler>().Single();
            await handler.HandleAsync(message, Ct);
        }
    }

    [Fact]
    public async Task An_upload_is_given_out_only_after_the_virus_check_and_every_read_is_audited()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var file = await UploadAsync(doctor, Form(Png, "..\\Anna smile <1>.PNG", "Photo", tooth: 11, description: "Before whitening"));
        Assert.Equal(("Photo", "Anna smile 1.PNG", "image/png", 11, "Pending"), (file.Category, file.FileName, file.ContentType, file.Tooth!.Value, file.ScanStatus));
        Assert.Equal((Png.Length, "Doctor AB", "Before whitening"), ((int)file.Size, file.UploadedBy, file.Description));

        Assert.Equal("notScanned", (await ProblemAsync(doctor.GetAsync(Url($"/files/{file.Id}/content"), Ct), HttpStatusCode.BadRequest)).GetProperty("code").GetString());

        await ScanPendingAsync();
        await ScanPendingAsync(); // at-least-once delivery: a second run changes nothing
        var response = await doctor.GetAsync(Url($"/files/{file.Id}/content"), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Png, await response.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("inline", response.Content.Headers.ContentDisposition!.DispositionType);

        var list = await doctor.GetFromJsonAsync<List<PatientFileDto>>(Url($"/patients/{_patient}/files?tooth=11"), Ct);
        Assert.Equal("Clean", Assert.Single(list!).ScanStatus);
        Assert.Empty((await doctor.GetFromJsonAsync<List<PatientFileDto>>(Url($"/patients/{_patient}/files?tooth=12"), Ct))!);

        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var stored = await db.PatientFiles.SingleAsync(f => f.Id == file.Id, Ct);
        Assert.DoesNotContain("Anna", stored.ProtectedContent, StringComparison.Ordinal);
        Assert.DoesNotContain("whitening", stored.ProtectedContent, StringComparison.Ordinal);
        Assert.Equal($"patient-files/{_data.TenantA:N}/{file.Id:N}", stored.StorageKey); // ids only
        var audit = await db.AuditLog.Where(a => a.EntityType == "PatientFiles" || a.EntityType == "PatientFile").ToListAsync(Ct);
        Assert.Contains(audit, a => a.Action == "Viewed" && a.EntityId == _patient.ToString());
        Assert.Single(audit, a => a.Action == "Downloaded" && a.EntityId == file.Id.ToString());
        Assert.Contains(audit, a => a.Action == "Created" && a.EntityId == file.Id.ToString());
    }

    [Fact]
    public async Task Uploads_are_checked_by_content_size_and_name()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        async Task<string?> CodeAsync(MultipartFormDataContent form) =>
            (await ProblemAsync(doctor.PostAsync(Url($"/patients/{_patient}/files"), form, Ct), HttpStatusCode.BadRequest)).GetProperty("code").GetString();

        Assert.Equal("unsupportedFormat", await CodeAsync(Form(Encoding.ASCII.GetBytes("MZ fake program"), "xray.png")));
        Assert.Equal("unsupportedFormat", await CodeAsync(Form(Png, "xray.pdf"))); // the name must match the content
        Assert.Equal("unsupportedFormat", await CodeAsync(Form(Encoding.ASCII.GetBytes("<svg onload=alert(1)>"), "logo.svg")));
        Assert.Equal("required", await CodeAsync(Form([], "empty.png")));
        Assert.Equal("tooLarge", await CodeAsync(Form([.. Png, .. new byte[20 * 1024 * 1024]], "huge.png")));
        Assert.Equal("invalid", await CodeAsync(Form(Png, "x.png", "Selfie")));
        Assert.Equal("invalid", await CodeAsync(Form(Png, "x.png", tooth: 19)));
        Assert.Equal("invalid", await CodeAsync(Form(Png, "x.png", encounterId: Guid.NewGuid())));
        Assert.DoesNotContain(_data.Factory.Files.Objects.Keys, k => k.StartsWith($"patient-files/{_data.TenantA:N}/", StringComparison.Ordinal));

        var pdf = await UploadAsync(doctor, Form(Pdf, "Referral.pdf", "Document"));
        Assert.Equal("application/pdf", pdf.ContentType);
    }

    [Fact]
    public async Task An_infected_file_is_deleted_from_storage_and_never_given_out()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        var infected = await UploadAsync(doctor, Form([.. Pdf, .. Encoding.ASCII.GetBytes(FakeMalwareScanner.Eicar)], "scan.pdf", "Document"));
        await ScanPendingAsync();

        var list = await doctor.GetFromJsonAsync<List<PatientFileDto>>(Url($"/patients/{_patient}/files"), Ct);
        Assert.Equal("Infected", list!.Single(f => f.Id == infected.Id).ScanStatus);
        Assert.Equal("notScanned", (await ProblemAsync(doctor.GetAsync(Url($"/files/{infected.Id}/content"), Ct), HttpStatusCode.BadRequest))
            .GetProperty("code").GetString());
        Assert.False(_data.Factory.Files.Objects.ContainsKey($"patient-files/{_data.TenantA:N}/{infected.Id:N}"));
    }

    [Fact]
    public async Task Files_of_a_visit_rights_withdrawal_and_another_clinic()
    {
        using var doctor = _data.Factory.CreateClientAs(TwoClinicsDatabase.SharedDoctor);
        Guid encounter;
        await using (var scope = _data.CreateScope(_data.TenantA, out var db))
        {
            var visit = await db.Appointments.FirstAsync(a => a.PatientId == _patient, Ct);
            encounter = await db.Encounters.Where(e => e.AppointmentId == visit.Id).Select(e => e.Id).SingleAsync(Ct);
        }

        var file = await UploadAsync(doctor, Form(Png, "after.png", "Xray", tooth: 36, encounterId: encounter));
        Assert.Equal(encounter, file.EncounterId);
        await ScanPendingAsync();
        Assert.Single((await doctor.GetFromJsonAsync<List<PatientFileDto>>(Url($"/patients/{_patient}/files?encounterId={encounter}"), Ct))!);

        // The reception sees no medical files and cannot upload them.
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/patients/{_patient}/files"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.GetAsync(Url($"/files/{file.Id}/content"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PostAsync(Url($"/patients/{_patient}/files"), Form(Png, "x.png"), Ct)).StatusCode);

        // A wrong upload is withdrawn with a reason: still listed, no longer given out.
        Assert.Equal("reason", (await ProblemAsync(doctor.PostAsJsonAsync(Url($"/files/{file.Id}/withdraw"), new PatientFileWithdrawRequest(" "), Ct),
            HttpStatusCode.BadRequest)).GetProperty("field").GetString());
        var withdrawn = await doctor.PostAsJsonAsync(Url($"/files/{file.Id}/withdraw"), new PatientFileWithdrawRequest("Wrong patient"), Ct);
        Assert.Equal("Wrong patient", (await withdrawn.Content.ReadFromJsonAsync<PatientFileDto>(Ct))!.WithdrawnReason);
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.GetAsync(Url($"/files/{file.Id}/content"), Ct)).StatusCode);

        // A file of clinic B is not found from clinic A, even for the doctor who works in both.
        Guid fileOfB;
        await using (var scope = _data.CreateScope(_data.TenantB, out var dbB))
        {
            fileOfB = await dbB.PatientFiles.Select(f => f.Id).SingleAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync(Url($"/files/{fileOfB}/content"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.PostAsJsonAsync(Url($"/files/{fileOfB}/withdraw"), new PatientFileWithdrawRequest("x"), Ct)).StatusCode);
    }

    [Fact]
    public async Task The_clinic_logo_is_shown_once_checked_and_only_the_owner_changes_it()
    {
        using var owner = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        using var reception = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);
        Assert.Equal("Pending", (await owner.GetFromJsonAsync<ClinicLogoResponse>(Url("/clinic/logo/status"), Ct))!.Status); // fixture upload
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.DeleteAsync(Url("/clinic/logo"), Ct)).StatusCode);
        await owner.DeleteAsync(Url("/clinic/logo"), Ct);
        Assert.Equal("None", (await owner.GetFromJsonAsync<ClinicLogoResponse>(Url("/clinic/logo/status"), Ct))!.Status);

        using var logoForm = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "logo.png" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await reception.PostAsync(Url("/clinic/logo"), logoForm, Ct)).StatusCode);
        using var pdfForm = new MultipartFormDataContent { { new ByteArrayContent(Pdf), "file", "logo.pdf" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync(Url("/clinic/logo"), pdfForm, Ct)).StatusCode);
        using var bigForm = new MultipartFormDataContent { { new ByteArrayContent([.. Png, .. new byte[1024 * 1024]]), "file", "logo.png" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync(Url("/clinic/logo"), bigForm, Ct)).StatusCode);

        using var form = new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "logo.png" } };
        var uploaded = await (await owner.PostAsync(Url("/clinic/logo"), form, Ct)).Content.ReadFromJsonAsync<ClinicLogoResponse>(Ct);
        Assert.Equal(("Pending", (Guid?)null), (uploaded!.Status, uploaded.Version));
        Assert.Equal(HttpStatusCode.NotFound, (await reception.GetAsync(Url("/clinic/logo"), Ct)).StatusCode);

        await ScanPendingAsync();
        var ready = await reception.GetFromJsonAsync<ClinicLogoResponse>(Url("/clinic/logo/status"), Ct);
        Assert.Equal("Ready", ready!.Status);
        Assert.NotNull(ready.Version);
        Assert.Equal(Png, await reception.GetByteArrayAsync(Url("/clinic/logo"), Ct));

        var removed = await (await owner.DeleteAsync(Url("/clinic/logo"), Ct)).Content.ReadFromJsonAsync<ClinicLogoResponse>(Ct);
        Assert.Equal("None", removed!.Status);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(Url("/clinic/logo"), Ct)).StatusCode);
    }
}
