using System.Security.Cryptography;
using System.Text;
using DentaClinicHub.Application.Common;
using Microsoft.Extensions.Options;

namespace DentaClinicHub.Infrastructure.Security;

public sealed class PatientDataProtectionOptions
{
    public const string Section = "PatientData";

    /// <summary>Base64 of a 32-byte AES key. Required; never committed except the local dev value.</summary>
    public string? EncryptionKey { get; set; }
}

/// <summary>
/// AES-256-GCM with a random 96-bit nonce per value. Stored form: "v1:" + base64(nonce | ciphertext | tag).
/// The version prefix allows key rotation later without guessing the format.
/// </summary>
public sealed class AesGcmPatientDataProtector : IPatientDataProtector
{
    private const string Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public AesGcmPatientDataProtector(IOptions<PatientDataProtectionOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var configured = options.Value.EncryptionKey;
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new InvalidOperationException("PatientData:EncryptionKey is not configured.");
        }

        _key = Convert.FromBase64String(configured);
        if (_key.Length != 32)
        {
            throw new InvalidOperationException("PatientData:EncryptionKey must be 32 bytes (base64).");
        }
    }

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        var data = Encoding.UTF8.GetBytes(plaintext);
        var buffer = new byte[NonceSize + data.Length + TagSize];
        var nonce = buffer.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, data, buffer.AsSpan(NonceSize, data.Length), buffer.AsSpan(NonceSize + data.Length, TagSize));
        return Prefix + Convert.ToBase64String(buffer);
    }

    public string Unprotect(string protectedValue)
    {
        ArgumentNullException.ThrowIfNull(protectedValue);
        if (!protectedValue.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new CryptographicException("Unknown protected value format.");
        }

        var buffer = Convert.FromBase64String(protectedValue[Prefix.Length..]);
        var length = buffer.Length - NonceSize - TagSize;
        if (length < 0)
        {
            throw new CryptographicException("Protected value is too short.");
        }

        var data = new byte[length];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(buffer.AsSpan(0, NonceSize), buffer.AsSpan(NonceSize, length), buffer.AsSpan(NonceSize + length, TagSize), data);
        return Encoding.UTF8.GetString(data);
    }
}
