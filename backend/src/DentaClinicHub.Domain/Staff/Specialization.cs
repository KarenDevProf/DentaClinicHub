namespace DentaClinicHub.Domain.Staff;

/// <summary>
/// Fixed list of dental specializations (spec section 07). Codes are stored; the UI translates them.
/// A fixed list keeps search and the future marketplace filters consistent across clinics.
/// </summary>
public static class Specialization
{
    public static IReadOnlyList<string> All { get; } =
    [
        "General", "Therapy", "Endodontics", "Periodontics", "Surgery", "Implantology",
        "Orthodontics", "Prosthodontics", "Pediatric", "Hygiene", "Radiology",
    ];

    private static readonly HashSet<string> Known = new(All, StringComparer.Ordinal);

    public static bool IsKnown(string code) => Known.Contains(code);
}
