using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.Application.Identity;

/// <summary>Makes sure a DentaClinicHub user has an identity provider account linked by (issuer, subject).</summary>
public sealed class IdentityLinkService(IIdentityProviderAdmin idp)
{
    /// <summary>
    /// Links the user to an IdP account, creating the account if needed.
    /// Returns the IdP user id when a new account was created (it still needs the setup email), otherwise null.
    /// Linking by email is safe here only because staff accounts are created by the clinic and the IdP verifies
    /// the email before first login (verifyEmail + VERIFY_EMAIL required action).
    /// </summary>
    public async Task<string?> EnsureLinkedAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (user.IdentitySubject is not null)
        {
            return null;
        }

        var existing = await idp.FindUserIdByEmailAsync(user.Email, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            user.LinkIdentity(idp.Issuer, existing);
            return null;
        }

        var created = await idp.CreateUserAsync(user.Email, user.DisplayName, cancellationToken).ConfigureAwait(false);
        user.LinkIdentity(idp.Issuer, created);
        return created;
    }
}
