using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinical;

/// <summary>Tooth surfaces (spec 14). Which ones a tooth has depends on its type and jaw.</summary>
public static class ToothSurfaces
{
    public const string Mesial = "mesial";
    public const string Distal = "distal";
    public const string Occlusal = "occlusal";
    public const string Incisal = "incisal";
    public const string Buccal = "buccal";
    public const string Labial = "labial";
    public const string Lingual = "lingual";
    public const string Palatal = "palatal";
}

/// <summary>
/// FDI two-digit numbering: permanent teeth 11–18, 21–28, 31–38, 41–48; primary teeth 51–55, 61–65, 71–75, 81–85.
/// A rule of the notation, not a diagnosis: which teeth a patient has is up to the doctor.
/// </summary>
public static class Fdi
{
    public static IReadOnlyList<int> PermanentTeeth { get; } =
        [.. new[] { 1, 2, 3, 4 }.SelectMany(q => Enumerable.Range(1, 8).Select(i => (q * 10) + i))];

    public static IReadOnlyList<int> PrimaryTeeth { get; } =
        [.. new[] { 5, 6, 7, 8 }.SelectMany(q => Enumerable.Range(1, 5).Select(i => (q * 10) + i))];

    public static bool IsValid(int tooth) => tooth / 10 is >= 1 and <= 8 && tooth % 10 >= 1 && tooth % 10 <= (tooth / 10 <= 4 ? 8 : 5);

    public static bool IsPrimary(int tooth) => tooth / 10 >= 5;

    /// <summary>Quadrants 1, 2, 5, 6 are the upper jaw.</summary>
    public static bool IsUpper(int tooth) => (tooth / 10) is 1 or 2 or 5 or 6;

    /// <summary>Incisors and canines (positions 1–3) have an incisal edge and a labial side; the rest chew (occlusal, buccal).</summary>
    public static bool IsAnterior(int tooth) => tooth % 10 <= 3;

    public static IReadOnlyList<string> SurfacesOf(int tooth)
    {
        if (!IsValid(tooth))
        {
            throw new DomainValidationException("tooth", ValidationCodes.Invalid, "Not an FDI tooth number.");
        }

        var inner = IsUpper(tooth) ? ToothSurfaces.Palatal : ToothSurfaces.Lingual;
        return IsAnterior(tooth)
            ? [ToothSurfaces.Mesial, ToothSurfaces.Distal, ToothSurfaces.Incisal, ToothSurfaces.Labial, inner]
            : [ToothSurfaces.Mesial, ToothSurfaces.Distal, ToothSurfaces.Occlusal, ToothSurfaces.Buccal, inner];
    }

    /// <summary>
    /// Checks surfaces chosen for an optional tooth (a procedure, a plan item) and returns them in the tooth's order.
    /// Surfaces need a tooth; an empty list means the whole tooth or no tooth.
    /// </summary>
    public static IReadOnlyList<string> CheckSurfaces(int? tooth, IEnumerable<string>? surfaces)
    {
        var chosen = (surfaces ?? []).Distinct(StringComparer.Ordinal).ToList();
        if (tooth is not { } t)
        {
            return chosen.Count == 0
                ? []
                : throw new DomainValidationException("surfaces", ValidationCodes.Invalid, "Surfaces need a tooth.");
        }

        var allowed = SurfacesOf(t);
        if (chosen.Any(s => !allowed.Contains(s)))
        {
            throw new DomainValidationException("surfaces", ValidationCodes.Invalid, $"Tooth {t} has no such surface.");
        }

        return [.. allowed.Where(chosen.Contains)];
    }
}

/// <summary>What a condition describes: something seen on the tooth, or work already in the mouth.</summary>
public enum ToothConditionKind
{
    Finding,
    Restoration,
}

/// <summary>
/// The draft dictionary of tooth conditions (spec 14), to be reviewed by a dentist. Diagnoses (4.4) and planned or
/// done treatment (4.4, 4.5) are separate records, not conditions. "Healthy" is an observation the doctor confirms;
/// a tooth with no record is "no data".
/// </summary>
public sealed record ToothConditionType(string Code, ToothConditionKind Kind, bool OnSurfaces)
{
    public const string Healthy = "healthy";
    public const string Caries = "caries";
    public const string Fracture = "fracture";
    public const string Missing = "missing";
    public const string Filling = "filling";
    public const string Crown = "crown";
    public const string Implant = "implant";
    public const string RootCanal = "rootCanal";
    public const string Bridge = "bridge";
    public const string Other = "other";

    public static IReadOnlyList<ToothConditionType> All { get; } =
    [
        new(Healthy, ToothConditionKind.Finding, false),
        new(Caries, ToothConditionKind.Finding, true),
        new(Fracture, ToothConditionKind.Finding, true),
        new(Missing, ToothConditionKind.Finding, false),
        new(Filling, ToothConditionKind.Restoration, true),
        new(Crown, ToothConditionKind.Restoration, false),
        new(Implant, ToothConditionKind.Restoration, false),
        new(RootCanal, ToothConditionKind.Restoration, false),
        new(Bridge, ToothConditionKind.Restoration, false),
        new(Other, ToothConditionKind.Finding, true),
    ];

    /// <summary>Conditions a done procedure can leave on a tooth (task 4.4): restorations, and "missing" after an extraction.</summary>
    public static IReadOnlyList<string> ProcedureEffects { get; } = [Filling, Crown, Implant, RootCanal, Bridge, Missing];

    public static ToothConditionType Find(string? code) =>
        All.FirstOrDefault(c => c.Code == code) ?? throw new DomainValidationException("conditions", ValidationCodes.Invalid, $"Unknown condition '{code}'.");
}

/// <summary>One condition of a tooth; surfaces only for conditions that sit on surfaces (empty = the whole tooth).</summary>
public sealed record ToothCondition(string Code, IReadOnlyList<string> Surfaces)
{
    public bool Equals(ToothCondition? other) => other is not null && Code == other.Code && Surfaces.SequenceEqual(other.Surfaces);

    public override int GetHashCode() => HashCode.Combine(Code, string.Join(',', Surfaces));
}

/// <summary>
/// The full state of one tooth as the doctor records it. Every save is a new version of the tooth (append-only), so
/// the chart "as of a date" is the latest version of each tooth up to that date. An empty list means "no data".
/// </summary>
public sealed record ToothState
{
    public const int NoteMaxLength = 1000;

    public ToothState(int tooth, IEnumerable<ToothCondition>? conditions, string? note)
    {
        if (!Fdi.IsValid(tooth))
        {
            throw new DomainValidationException("tooth", ValidationCodes.Invalid, "Not an FDI tooth number.");
        }

        var allowed = Fdi.SurfacesOf(tooth);
        var list = new List<ToothCondition>();
        foreach (var c in conditions ?? [])
        {
            ArgumentNullException.ThrowIfNull(c);
            var type = ToothConditionType.Find(c.Code);
            var surfaces = (c.Surfaces ?? []).Distinct(StringComparer.Ordinal).ToList();
            if (!type.OnSurfaces && surfaces.Count > 0)
            {
                throw new DomainValidationException("surfaces", ValidationCodes.Invalid, $"'{type.Code}' is recorded for the whole tooth.");
            }

            if (surfaces.Any(s => !allowed.Contains(s)))
            {
                throw new DomainValidationException("surfaces", ValidationCodes.Invalid, $"Tooth {tooth} has no such surface.");
            }

            if (list.Any(x => x.Code == type.Code))
            {
                throw new DomainValidationException("conditions", ValidationCodes.Duplicate, $"'{type.Code}' is listed twice.");
            }

            // Kept in the tooth's surface order, so equal states compare equal.
            list.Add(new ToothCondition(type.Code, [.. allowed.Where(surfaces.Contains)]));
        }

        var codes = list.Select(c => c.Code).ToHashSet();
        if (codes.Contains(ToothConditionType.Healthy) && codes.Count > 1)
        {
            throw new DomainValidationException("conditions", ValidationCodes.Contradictory, "A healthy tooth has no other conditions.");
        }

        if (codes.Contains(ToothConditionType.Missing) && codes.Except([ToothConditionType.Missing, ToothConditionType.Bridge]).Any())
        {
            throw new DomainValidationException("conditions", ValidationCodes.Contradictory, "A missing tooth can only be part of a bridge.");
        }

        Tooth = tooth;
        Conditions = [.. ToothConditionType.All.Select(t => list.FirstOrDefault(c => c.Code == t.Code)).OfType<ToothCondition>()];
        Note = Clinics.FieldRules.Optional("note", note, NoteMaxLength);
    }

    public int Tooth { get; }

    /// <summary>In dictionary order.</summary>
    public IReadOnlyList<ToothCondition> Conditions { get; }

    public string? Note { get; }

    public bool IsNoData => Conditions.Count == 0;

    /// <summary>
    /// The tooth after a done procedure (task 4.4) that leaves <paramref name="effect"/> on it: "healthy" is no longer
    /// true, a filling covers caries on its surfaces, an extraction leaves only "missing", an implant replaces "missing".
    /// Anything else recorded stays; the result is checked like any saved state.
    /// </summary>
    public ToothState AfterProcedure(string effect, IReadOnlyCollection<string> surfaces, string? note)
    {
        ArgumentNullException.ThrowIfNull(surfaces);
        if (!ToothConditionType.ProcedureEffects.Contains(effect))
        {
            throw new DomainValidationException("chartCondition", ValidationCodes.Invalid, "Not a condition a procedure leaves on a tooth.");
        }

        if (effect == ToothConditionType.Missing)
        {
            return new ToothState(Tooth, [new ToothCondition(ToothConditionType.Missing, [])], note);
        }

        var onSurfaces = ToothConditionType.Find(effect).OnSurfaces;
        var result = new List<ToothCondition>();
        foreach (var c in Conditions)
        {
            if (c.Code == ToothConditionType.Healthy || (effect == ToothConditionType.Implant && c.Code == ToothConditionType.Missing))
            {
                continue;
            }

            if (c.Code == ToothConditionType.Caries && effect == ToothConditionType.Filling)
            {
                var left = c.Surfaces.Except(surfaces).ToList();
                if (surfaces.Count == 0 || left.Count == 0)
                {
                    continue;
                }

                result.Add(c with { Surfaces = left });
                continue;
            }

            if (c.Code == effect && onSurfaces)
            {
                result.Add(c with { Surfaces = [.. c.Surfaces.Union(surfaces)] });
                continue;
            }

            if (c.Code != effect)
            {
                result.Add(c);
            }
        }

        if (!result.Any(c => c.Code == effect))
        {
            result.Add(new ToothCondition(effect, onSurfaces ? [.. surfaces] : []));
        }

        return new ToothState(Tooth, result, note);
    }
}

/// <summary>One saved version of a tooth (append-only): who, when, at which visit, and why if it corrects an earlier one.</summary>
public sealed class ToothRecord : Entity, ITenantOwned, IAuditable
{
    public const int ReasonMaxLength = 500;

    private ToothRecord()
    {
        ProtectedContent = string.Empty;
    }

    public ToothRecord(Guid tenantId, Guid patientId, int tooth, int version, string protectedContent, Guid? encounterId, string? reason,
        Guid? authorUserId, DateTimeOffset nowUtc)
    {
        if (!Fdi.IsValid(tooth))
        {
            throw new DomainValidationException("tooth", ValidationCodes.Invalid, "Not an FDI tooth number.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        ArgumentException.ThrowIfNullOrEmpty(protectedContent);
        TenantId = tenantId;
        PatientId = patientId;
        Tooth = tooth;
        Version = version;
        ProtectedContent = protectedContent;
        EncounterId = encounterId;
        Reason = Clinics.FieldRules.Optional("reason", reason, ReasonMaxLength);
        AuthorUserId = authorUserId;
        RecordedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>FDI number.</summary>
    public int Tooth { get; private set; }

    /// <summary>1, 2, 3… per patient and tooth; unique, so two saves on the same version cannot both win.</summary>
    public int Version { get; private set; }

    /// <summary>The <see cref="ToothState"/> as encrypted JSON (medical data, ADR 0023/0025).</summary>
    public string ProtectedContent { get; private set; }

    /// <summary>The visit at which it was recorded, if any.</summary>
    public Guid? EncounterId { get; private set; }

    /// <summary>Why an earlier record is corrected (optional; a change after treatment needs no reason).</summary>
    public string? Reason { get; private set; }

    public Guid? AuthorUserId { get; private set; }

    public DateTimeOffset RecordedAtUtc { get; private set; }
}
