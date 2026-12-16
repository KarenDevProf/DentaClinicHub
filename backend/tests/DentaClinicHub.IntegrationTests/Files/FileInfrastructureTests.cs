using System.Text;
using Azure;
using DentaClinicHub.Infrastructure.Files;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Options;
using Testcontainers.Azurite;

namespace DentaClinicHub.IntegrationTests.Files;

/// <summary>Starts the real Azurite and ClamAV containers that docker compose uses in dev.</summary>
public sealed class FileInfrastructureFixture : IAsyncLifetime
{
    public const int ClamdPort = 3310;

    public AzuriteContainer Azurite { get; } = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.38.0")
        .WithInMemoryPersistence()
        .WithCommand("--skipApiVersionCheck") // the SDK can be newer than the emulator; production uses real Azure Storage
        .Build();

    // The official image ships its signature database, so no internet is needed; clamd needs ~30-60 s to load it.
    public IContainer ClamAv { get; } = new ContainerBuilder("clamav/clamav:1.4")
        .WithPortBinding(ClamdPort, true)
        .WithEnvironment("CLAMAV_NO_FRESHCLAMD", "true")
        .WithEnvironment("CLAMAV_NO_MILTERD", "true")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("socket found, clamd started", o => o.WithTimeout(TimeSpan.FromMinutes(4))))
        .Build();

    public async ValueTask InitializeAsync() => await Task.WhenAll(Azurite.StartAsync(), ClamAv.StartAsync());

    public async ValueTask DisposeAsync()
    {
        await Azurite.DisposeAsync();
        await ClamAv.DisposeAsync();
    }
}

public sealed class FileInfrastructureTests(FileInfrastructureFixture containers) : IClassFixture<FileInfrastructureFixture>
{
    // The standard anti-virus test string (not a virus); built in two parts so that scanners on dev machines leave this file alone.
    private static readonly byte[] Eicar = Encoding.ASCII.GetBytes(@"X5O!P%@AP[4\PZX54(P^)7CC)7}$" + "EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ClamAvScanner Scanner() => new(Options.Create(new ClamAvOptions
    {
        Host = containers.ClamAv.Hostname,
        Port = containers.ClamAv.GetMappedPublicPort(FileInfrastructureFixture.ClamdPort),
    }));

    [Fact]
    public async Task Blob_storage_keeps_objects_private_never_overwrites_and_deletes()
    {
        var storage = new AzureBlobFileStorage(Options.Create(new FileStorageOptions
        {
            ConnectionString = containers.Azurite.GetConnectionString(),
            Container = "dch-files-test",
        }));
        var key = $"patient-files/{Guid.NewGuid():N}/{Guid.NewGuid():N}";
        await storage.PutAsync(key, new MemoryStream([1, 2, 3]), "image/png", Ct);

        await using (var read = await storage.OpenReadAsync(key, Ct))
        {
            using var copy = new MemoryStream();
            await read!.CopyToAsync(copy, Ct);
            Assert.Equal([1, 2, 3], copy.ToArray());
        }

        await Assert.ThrowsAsync<RequestFailedException>(() => storage.PutAsync(key, new MemoryStream([9]), "image/png", Ct));

        var container = new Azure.Storage.Blobs.BlobContainerClient(containers.Azurite.GetConnectionString(), "dch-files-test");
        Assert.Equal(Azure.Storage.Blobs.Models.PublicAccessType.None, (await container.GetAccessPolicyAsync(cancellationToken: Ct)).Value.BlobPublicAccess);

        await storage.DeleteAsync(key, Ct);
        await storage.DeleteAsync(key, Ct); // idempotent
        Assert.Null(await storage.OpenReadAsync(key, Ct));
    }

    [Fact]
    public async Task Clamd_finds_the_test_signature_and_passes_a_clean_image()
    {
        var scanner = Scanner();
        var infected = await scanner.ScanAsync(new MemoryStream(Eicar), Ct);
        Assert.True(infected.Infected);
        Assert.Contains("Eicar", infected.Signature, StringComparison.OrdinalIgnoreCase);

        // Larger than one INSTREAM chunk.
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[200_000]];
        Assert.Equal(new(false, null), await scanner.ScanAsync(new MemoryStream(png), Ct));
    }

    [Theory]
    [InlineData("stream: OK", false, null, false)]
    [InlineData("stream: Eicar-Test-Signature FOUND", true, "Eicar-Test-Signature", false)]
    [InlineData("INSTREAM size limit exceeded. ERROR", false, "INSTREAM size limit exceeded. ERROR", true)]
    public void Clamd_replies_are_read(string reply, bool infected, string? signature, bool error) =>
        Assert.Equal(new(infected, signature, error), ClamAvScanner.Parse(reply));

    [Fact]
    public void An_unknown_clamd_reply_is_an_error() => Assert.Throws<InvalidOperationException>(() => ClamAvScanner.Parse("UNKNOWN COMMAND"));
}
