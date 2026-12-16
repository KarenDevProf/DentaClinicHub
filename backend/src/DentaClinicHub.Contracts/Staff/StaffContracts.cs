namespace DentaClinicHub.Contracts.Staff;

/// <summary>One clinic member: access (status, roles) and work profile.</summary>
/// <param name="Status">Invited, Active or Disabled.</param>
/// <param name="Roles">Role codes, e.g. ClinicOwner, Doctor.</param>
/// <param name="IsDoctor">Has the Doctor role; doctor fields of the profile apply.</param>
/// <param name="IsSelf">This is the caller's own membership.</param>
/// <param name="CanManage">The caller may change roles and access: has Employees.Manage and every permission the member has.</param>
/// <param name="CanEditProfile">The caller may change the profile and weekly schedule (Employees.Manage).</param>
/// <param name="CanEditTimeOff">The caller may add or remove schedule exceptions: Employees.Manage, or the doctor themself.</param>
public sealed record MemberDetailsResponse(
    Guid MembershipId,
    Guid UserId,
    string DisplayName,
    string Email,
    string Status,
    IReadOnlyList<string> Roles,
    bool IsDoctor,
    bool IsSelf,
    bool CanManage,
    bool CanEditProfile,
    bool CanEditTimeOff,
    EmployeeProfileResponse Profile);

/// <param name="Specializations">Codes from GET /specializations.</param>
/// <param name="CalendarColor">"#RRGGBB" or null.</param>
public sealed record EmployeeProfileResponse(
    string? Phone,
    string? JobTitle,
    IReadOnlyList<Guid> BranchIds,
    IReadOnlyList<string> Specializations,
    string? CalendarColor);

public sealed record SaveEmployeeProfileRequest(
    string? Phone,
    string? JobTitle,
    IReadOnlyList<Guid>? BranchIds,
    IReadOnlyList<string>? Specializations,
    string? CalendarColor);

/// <summary>The full new set of role codes (at least one).</summary>
public sealed record SetMemberRolesRequest(IReadOnlyList<string> Roles);
