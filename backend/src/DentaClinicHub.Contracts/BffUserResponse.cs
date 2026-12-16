namespace DentaClinicHub.Contracts;

/// <summary>GET /bff/user. CsrfToken must be sent as X-CSRF-TOKEN on every mutation through the BFF.</summary>
public sealed record BffUserResponse(string Subject, string Name, string? Email, string CsrfToken);
