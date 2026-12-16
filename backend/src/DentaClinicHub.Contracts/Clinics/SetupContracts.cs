namespace DentaClinicHub.Contracts.Clinics;

/// <summary>
/// First-setup checklist of a clinic (task 2.6), computed by the server from the clinic's own data.
/// Step keys, in order: clinicDetails, branchHours, chairs, doctors, doctorSchedules, servicePrices.
/// </summary>
public sealed record SetupStatusResponse(bool IsComplete, IReadOnlyList<SetupStepResponse> Steps);

public sealed record SetupStepResponse(string Key, bool Done);
