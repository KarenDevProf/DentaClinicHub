using DentaClinicHub.Domain.Clinics;

namespace DentaClinicHub.Domain.Clinical;

/// <summary>Whether the patient is pregnant, as last asked. Unknown is not the same as "no".</summary>
public enum PregnancyStatus
{
    Unknown = 0,
    No = 1,
    Yes = 2,
}

/// <summary>Kinds of medical warnings shown before treatment (task 4.1).</summary>
public static class MedicalAlertKinds
{
    public const string Allergy = "allergy";
    public const string Contraindication = "contraindication";
    public const string Pregnancy = "pregnancy";
}

/// <summary>A warning a doctor must see before treatment; Text is what the clinic wrote (none for pregnancy).</summary>
public sealed record MedicalAlert(string Kind, string? Text);

/// <summary>
/// The patient's medical history as one version (spec 08, task 4.1): allergies, chronic conditions, medications,
/// contraindications, pregnancy and free notes. Free text on purpose: the lists for these fields are a draft until a
/// dentist reviews them, and no field is filled in by default ("not asked" differs from "none").
/// </summary>
public sealed record MedicalHistory
{
    public const int ShortTextMaxLength = 1000;
    public const int LongTextMaxLength = 4000;

    public MedicalHistory(
        string? allergies,
        bool noKnownAllergies,
        string? chronicConditions,
        string? medications,
        string? contraindications,
        PregnancyStatus pregnancy,
        string? notes)
    {
        Allergies = FieldRules.Optional("allergies", allergies, ShortTextMaxLength);
        if (noKnownAllergies && Allergies is not null)
        {
            throw new DomainValidationException("noKnownAllergies", ValidationCodes.Invalid, "Either list the allergies or mark that there are none.");
        }

        NoKnownAllergies = noKnownAllergies;
        ChronicConditions = FieldRules.Optional("chronicConditions", chronicConditions, LongTextMaxLength);
        Medications = FieldRules.Optional("medications", medications, LongTextMaxLength);
        Contraindications = FieldRules.Optional("contraindications", contraindications, ShortTextMaxLength);
        Pregnancy = Enum.IsDefined(pregnancy)
            ? pregnancy
            : throw new DomainValidationException("pregnancy", ValidationCodes.Invalid, "Unknown pregnancy status.");
        Notes = FieldRules.Optional("notes", notes, LongTextMaxLength);
    }

    public string? Allergies { get; }

    public bool NoKnownAllergies { get; }

    public string? ChronicConditions { get; }

    public string? Medications { get; }

    public string? Contraindications { get; }

    public PregnancyStatus Pregnancy { get; }

    public string? Notes { get; }

    /// <summary>Warnings for the patient card and the calendar: allergies, contraindications, pregnancy.</summary>
    public IReadOnlyList<MedicalAlert> Alerts()
    {
        var alerts = new List<MedicalAlert>();
        if (Allergies is not null)
        {
            alerts.Add(new MedicalAlert(MedicalAlertKinds.Allergy, Allergies));
        }

        if (Contraindications is not null)
        {
            alerts.Add(new MedicalAlert(MedicalAlertKinds.Contraindication, Contraindications));
        }

        if (Pregnancy == PregnancyStatus.Yes)
        {
            alerts.Add(new MedicalAlert(MedicalAlertKinds.Pregnancy, null));
        }

        return alerts;
    }
}
