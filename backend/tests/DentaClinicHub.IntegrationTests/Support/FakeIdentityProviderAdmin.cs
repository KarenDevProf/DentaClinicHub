using System.Collections.Concurrent;
using DentaClinicHub.Application.Identity;

namespace DentaClinicHub.IntegrationTests.Support;

/// <summary>In-memory identity provider for API tests. Accounts get subject "idp-{email}" and the test issuer.</summary>
internal sealed class FakeIdentityProviderAdmin : IIdentityProviderAdmin
{
    private readonly ConcurrentDictionary<string, string> _users = new(StringComparer.OrdinalIgnoreCase);

    public ConcurrentBag<string> SetupEmailsSentTo { get; } = [];

    public string Issuer => TestAuthHandler.Issuer;

    public static string SubjectFor(string email) => "idp-" + email.ToLowerInvariant();

    public Task<string?> FindUserIdByEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(_users.TryGetValue(email, out var id) ? id : null);

    public Task<string> CreateUserAsync(string email, string displayName, CancellationToken cancellationToken) =>
        Task.FromResult(_users.GetOrAdd(email, SubjectFor));

    public Task<bool> SendAccountSetupEmailAsync(string userId, CancellationToken cancellationToken)
    {
        SetupEmailsSentTo.Add(userId);
        return Task.FromResult(true);
    }
}
