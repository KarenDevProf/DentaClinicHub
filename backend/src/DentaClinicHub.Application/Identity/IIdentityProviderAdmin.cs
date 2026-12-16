namespace DentaClinicHub.Application.Identity;

/// <summary>
/// Staff accounts in the identity provider (Keycloak). DentaClinicHub never stores passwords or OTP secrets;
/// it only creates the account and asks the IdP to email the user a setup link.
/// </summary>
public interface IIdentityProviderAdmin
{
    /// <summary>Issuer ("iss") of tokens for these accounts; stored with the user's subject.</summary>
    string Issuer { get; }

    Task<string?> FindUserIdByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>Creates a disabled-password account that must set a password, configure OTP and verify the email.</summary>
    Task<string> CreateUserAsync(string email, string displayName, CancellationToken cancellationToken);

    /// <summary>Emails the user a link to set a password and configure OTP. Returns false if sending failed.</summary>
    Task<bool> SendAccountSetupEmailAsync(string userId, CancellationToken cancellationToken);
}
