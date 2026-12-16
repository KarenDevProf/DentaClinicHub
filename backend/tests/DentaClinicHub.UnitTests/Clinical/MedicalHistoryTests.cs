using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinical;

namespace DentaClinicHub.UnitTests.Clinical;

public sealed class MedicalHistoryTests
{
    [Fact]
    public void Nothing_filled_in_means_no_warnings_and_unknown_pregnancy()
    {
        var history = new MedicalHistory(null, false, null, null, null, PregnancyStatus.Unknown, null);

        Assert.Empty(history.Alerts());
        Assert.False(history.NoKnownAllergies);
    }

    [Fact]
    public void Allergies_contraindications_and_pregnancy_become_warnings_in_that_order()
    {
        var history = new MedicalHistory(" Lidocaine ", false, "Asthma", null, "No adrenaline", PregnancyStatus.Yes, null);

        Assert.Equal(
            [new MedicalAlert(MedicalAlertKinds.Allergy, "Lidocaine"), new MedicalAlert(MedicalAlertKinds.Contraindication, "No adrenaline"),
             new MedicalAlert(MedicalAlertKinds.Pregnancy, null)],
            history.Alerts());
    }

    [Fact]
    public void Listing_allergies_and_marking_none_at_once_is_refused()
    {
        var error = Assert.Throws<DomainValidationException>(() => new MedicalHistory("Penicillin", true, null, null, null, PregnancyStatus.No, null));

        Assert.Equal("noKnownAllergies", error.Field);
    }

    [Fact]
    public void A_version_starts_at_one()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MedicalHistoryRevision(Guid.NewGuid(), Guid.NewGuid(), 0, "x", null, DateTimeOffset.UtcNow));
    }
}
