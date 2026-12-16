namespace DentaClinicHub.Domain.Clinics;

/// <summary>Days in the API are ISO 8601: 1 = Monday … 7 = Sunday.</summary>
public static class IsoDay
{
    public static int From(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;

    public static DayOfWeek ToDayOfWeek(int isoDay, string field) => isoDay is >= 1 and <= 7
        ? (DayOfWeek)(isoDay % 7)
        : throw new DomainValidationException(field, ValidationCodes.Invalid, "Day must be 1 (Monday) to 7 (Sunday).");
}
