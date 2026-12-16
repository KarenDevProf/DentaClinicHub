namespace DentaClinicHub.Contracts.Tenancy;

public sealed record MyTenantResponse(Guid TenantId, string Name, IReadOnlyList<string> Roles);

public sealed record TenantResponse(Guid Id, string Name, string Status, string DefaultLocale, string TimeZoneId, string Currency)
{
    /// <summary>Permissions of the caller in this tenant; the UI uses them to show or hide screens.</summary>
    public IReadOnlyList<string> MyPermissions { get; init; } = [];
}

public sealed record MemberResponse(Guid MembershipId, Guid UserId, string DisplayName, string Email, string Status, IReadOnlyList<string> Roles);

public sealed record RoleResponse(Guid Id, string Code, string Name, bool IsSystem, IReadOnlyList<string> Permissions);

public sealed record AuditLogEntryResponse(long Id, DateTimeOffset OccurredAtUtc, Guid? UserId, string Action, string EntityType, string? EntityId, string? ChangedProperties);

public sealed record InviteMemberRequest(string Email, string DisplayName, IReadOnlyList<string> Roles);

/// <param name="AccountCreated">A new sign-in account was created in the identity provider.</param>
/// <param name="SetupEmailSent">The account setup email (password + OTP) was sent.</param>
public sealed record InvitationResponse(Guid MembershipId, Guid UserId, string Status, bool AccountCreated, bool SetupEmailSent);

public sealed record PendingInvitationResponse(Guid TenantId, string TenantName, DateTimeOffset InvitedAtUtc);
