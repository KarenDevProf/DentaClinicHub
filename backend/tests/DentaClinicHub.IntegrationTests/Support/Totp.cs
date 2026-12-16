using System.Security.Cryptography;
using System.Text;

namespace DentaClinicHub.IntegrationTests.Support;

/// <summary>RFC 6238 TOTP (HMAC-SHA1, 6 digits, 30 s) as Keycloak computes it from the raw secret.</summary>
internal static class Totp
{
    public static string Code(string rawSecret, DateTimeOffset now)
    {
        var counter = now.ToUnixTimeSeconds() / 30;
        var message = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(message);
        }

#pragma warning disable CA5350 // TOTP (RFC 6238) is defined over HMAC-SHA1; this is what Keycloak's policy uses.
        var hash = HMACSHA1.HashData(Encoding.UTF8.GetBytes(rawSecret), message);
#pragma warning restore CA5350
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
}
