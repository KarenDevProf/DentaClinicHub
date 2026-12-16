namespace DentaClinicHub.Domain.Patients;

/// <summary>
/// The current text of each consent document, versioned. A consent stores the version, so a later change of the text
/// does not change what an earlier patient agreed to.
/// The personal data text is a DRAFT written by the development team: a lawyer must approve it before the pilot
/// (v2.1 §2.3, ROADMAP phase 3 questions). Change the version whenever the text changes.
/// </summary>
public static class ConsentTemplates
{
    public static ConsentTemplate PersonalData { get; } = new(
        ConsentKind.PersonalData,
        "pd-2026-12-draft",
        IsDraft: true,
        new Dictionary<string, string>
        {
            ["hy"] = "ՆԱԽԱԳԻԾ, ենթակա է իրավաբանի հաստատմանը։ Ես համաձայնում եմ, որ կլինիկան մշակի իմ անձնական և առողջական տվյալները՝ "
                + "ատամնաբուժական ծառայություններ մատուցելու, բժշկական փաստաթղթեր վարելու, հաշվարկներ կատարելու և ինձ հետ կապ պահպանելու "
                + "նպատակով՝ «Անձնական տվյալների պաշտպանության մասին» ՀՀ օրենքին համապատասխան։ Ես կարող եմ ցանկացած պահի հետ կանչել "
                + "համաձայնությունը՝ գրավոր դիմելով կլինիկա։",
            ["ru"] = "ЧЕРНОВИК, требует утверждения юристом. Я согласен(на) на обработку клиникой моих персональных данных и данных о "
                + "здоровье для оказания стоматологических услуг, ведения медицинской документации, расчётов и связи со мной в "
                + "соответствии с Законом РА «О защите персональных данных». Я могу отозвать согласие в любое время, письменно "
                + "обратившись в клинику.",
            ["en"] = "DRAFT, pending legal approval. I agree that the clinic processes my personal and health data to provide dental "
                + "care, keep medical records, handle payments and contact me, in accordance with the Law of the Republic of Armenia "
                + "on Personal Data Protection. I may withdraw this consent at any time by writing to the clinic.",
        });

    public static IReadOnlyList<ConsentTemplate> Current { get; } = [PersonalData];

    public static ConsentTemplate For(ConsentKind kind) =>
        Current.FirstOrDefault(t => t.Kind == kind)
        ?? throw new DomainValidationException("kind", ValidationCodes.Invalid, "Unknown consent kind.");
}

public sealed record ConsentTemplate(ConsentKind Kind, string Version, bool IsDraft, IReadOnlyDictionary<string, string> Text);
