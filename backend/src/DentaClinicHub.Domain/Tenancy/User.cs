using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Tenancy;

/// <summary>
/// A person who signs in (staff for now; customers come in phase 7). Global, not owned by a tenant.
/// Linked to the identity provider by (issuer, subject) — the GlobalIdentity of spec section 05.
/// </summary>
public sealed class User : Entity, IAuditable
{
    public const int EmailMaxLength = 320;
    public const int DisplayNameMaxLength = 200;

    private User()
    {
        Email = string.Empty;
        DisplayName = string.Empty;
    }

    public User(string email, string displayName, DateTimeOffset nowUtc)
    {
        Email = NormalizeEmail(email);
        DisplayName = ValidateDisplayName(displayName);
        CreatedAtUtc = nowUtc;
    }

    /// <summary>Lower-case, trimmed.</summary>
    public string Email { get; private set; }

    public string DisplayName { get; private set; }

    public string? IdentityIssuer { get; private set; }

    public string? IdentitySubject { get; private set; }

    public bool IsDisabled { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Binds the user to an identity provider account. A bound user cannot be re-bound to another account.</summary>
    public void LinkIdentity(string issuer, string subject)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        if (IdentitySubject is not null && (IdentityIssuer != issuer || IdentitySubject != subject))
        {
            throw new DomainException("User is already linked to another identity.");
        }

        IdentityIssuer = issuer;
        IdentitySubject = subject;
    }

    public void Disable() => IsDisabled = true;

    public static string NormalizeEmail(string email)
    {
        var normalized = email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized.Length is 0 or > EmailMaxLength || !normalized.Contains('@', StringComparison.Ordinal))
        {
            throw new DomainException("Email is not valid.");
        }

        return normalized;
    }

    private static string ValidateDisplayName(string displayName)
    {
        var trimmed = displayName?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > DisplayNameMaxLength)
        {
            throw new DomainException($"Display name must be 1-{DisplayNameMaxLength} characters.");
        }

        return trimmed;
    }
}
