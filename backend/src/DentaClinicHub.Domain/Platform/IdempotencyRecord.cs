using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Platform;

/// <summary>
/// Stored result of a request made with an Idempotency-Key (payments, bookings...). A repeated request with the
/// same key and the same body gets the stored response; the same key with a different body is a conflict.
/// </summary>
public sealed class IdempotencyRecord : ITenantOwned
{
    public const int KeyMaxLength = 100;
    public const int RequestHashLength = 64;

    private IdempotencyRecord()
    {
        Key = string.Empty;
        RequestHash = string.Empty;
    }

    public IdempotencyRecord(Guid tenantId, string key, string requestHash, DateTimeOffset createdAtUtc, TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestHash);
        if (key.Length > KeyMaxLength)
        {
            throw new DomainException($"Idempotency key must be at most {KeyMaxLength} characters.");
        }

        Id = Guid.CreateVersion7();
        TenantId = tenantId;
        Key = key;
        RequestHash = requestHash;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = createdAtUtc + lifetime;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Key { get; private set; }

    /// <summary>SHA-256 hex of method + path + body.</summary>
    public string RequestHash { get; private set; }

    public int? ResponseStatusCode { get; private set; }

    public string? ResponseBody { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public void Complete(int statusCode, string? responseBody)
    {
        ResponseStatusCode = statusCode;
        ResponseBody = responseBody;
    }
}
