namespace DentaClinicHub.Application.Common;

/// <summary>
/// Encrypts the most sensitive patient identifiers (ՀԾՀ) before they reach the database (ADR 0011).
/// The key lives outside the database: configuration locally, Azure Key Vault in production.
/// </summary>
public interface IPatientDataProtector
{
    string Protect(string plaintext);

    string Unprotect(string protectedValue);
}
