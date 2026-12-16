using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using DentaClinicHub.Application.Common;
using Microsoft.Extensions.Options;

namespace DentaClinicHub.Infrastructure.Files;

/// <summary>
/// <see cref="IMalwareScanner"/> over the clamd INSTREAM protocol: the content is sent in length-prefixed chunks and
/// clamd answers "stream: OK", "stream: &lt;signature&gt; FOUND" or "... ERROR". Nothing is written to clamd's disk.
/// </summary>
internal sealed class ClamAvScanner(IOptions<ClamAvOptions> options) : IMalwareScanner
{
    private const int ChunkSize = 64 * 1024;

    public async Task<MalwareScanResult> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var o = options.Value;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(o.Timeout);
        var ct = timeout.Token;

        using var client = new TcpClient();
        await client.ConnectAsync(o.Host, o.Port, ct).ConfigureAwait(false);
        var network = client.GetStream();
        await using (network.ConfigureAwait(false))
        {
            await network.WriteAsync("zINSTREAM\0"u8.ToArray(), ct).ConfigureAwait(false);
            var buffer = new byte[ChunkSize];
            var length = new byte[4];
            int n;
            while ((n = await content.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                BinaryPrimitives.WriteUInt32BigEndian(length, (uint)n);
                await network.WriteAsync(length, ct).ConfigureAwait(false);
                await network.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            }

            BinaryPrimitives.WriteUInt32BigEndian(length, 0);
            await network.WriteAsync(length, ct).ConfigureAwait(false);

            var reply = new MemoryStream();
            while ((n = await network.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                reply.Write(buffer, 0, n);
                if (buffer[n - 1] == 0)
                {
                    break;
                }
            }

            return Parse(Encoding.ASCII.GetString(reply.ToArray()).TrimEnd('\0', '\n', ' '));
        }
    }

    /// <summary>Reads clamd's answer to one INSTREAM request.</summary>
    internal static MalwareScanResult Parse(string reply)
    {
        var text = reply.StartsWith("stream: ", StringComparison.Ordinal) ? reply["stream: ".Length..] : reply;
        if (text == "OK")
        {
            return new MalwareScanResult(false, null);
        }

        if (text.EndsWith(" FOUND", StringComparison.Ordinal))
        {
            return new MalwareScanResult(true, text[..^" FOUND".Length]);
        }

        return text.EndsWith("ERROR", StringComparison.Ordinal)
            ? new MalwareScanResult(false, text, Error: true)
            : throw new InvalidOperationException($"Unexpected clamd reply: {reply}");
    }
}
