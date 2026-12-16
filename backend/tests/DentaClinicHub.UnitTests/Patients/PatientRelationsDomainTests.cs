using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Patients;

namespace DentaClinicHub.UnitTests.Patients;

/// <summary>Task 3.2: representatives, consents and notes.</summary>
public class PatientRelationsDomainTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Child = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private static DomainValidationException Invalid(Action action) => Assert.Throws<DomainValidationException>(action);

    [Theory]
    [InlineData("2009-03-02", true)] // turns 18 tomorrow
    [InlineData("2009-03-01", false)] // 18 today
    [InlineData("1990-05-01", false)]
    public void A_patient_is_a_minor_until_the_eighteenth_birthday(string dateOfBirth, bool minor)
    {
        var patient = new Patient(Tenant, 1,
            new PatientDetails("Aram", "Demoyan", null, DateOnly.Parse(dateOfBirth, System.Globalization.CultureInfo.InvariantCulture),
                null, null, null, null, "hy-AM", null, null),
            new DateOnly(2027, 3, 1), Now);

        Assert.Equal(minor, patient.IsMinorOn(new DateOnly(2027, 3, 1)));
    }

    [Fact]
    public void A_patient_without_a_birth_date_is_not_treated_as_a_minor()
    {
        var patient = new Patient(Tenant, 1,
            new PatientDetails("Aram", "Demoyan", null, null, null, null, null, null, "hy-AM", null, null), new DateOnly(2027, 3, 1), Now);

        Assert.False(patient.IsMinorOn(new DateOnly(2027, 3, 1)));
    }

    [Fact]
    public void A_representative_is_either_a_patient_card_or_a_name()
    {
        Assert.Equal(ValidationCodes.Required, Invalid(() =>
            _ = new PatientGuardian(Tenant, Child, new GuardianDetails(null, "  ", null, GuardianRelationship.Mother), Now)).Code);
        Assert.Equal(ValidationCodes.Required, Invalid(() =>
            _ = new PatientGuardian(Tenant, Child, new GuardianDetails(Guid.CreateVersion7(), "Anna", null, GuardianRelationship.Mother), Now)).Code);
        Assert.Equal(ValidationCodes.Self, Invalid(() =>
            _ = new PatientGuardian(Tenant, Child, new GuardianDetails(Child, null, null, GuardianRelationship.Mother), Now)).Code);
        Assert.Equal(ValidationCodes.Invalid, Invalid(() =>
            _ = new PatientGuardian(Tenant, Child, new GuardianDetails(null, "Anna", null, (GuardianRelationship)99), Now)).Code);

        var byName = new PatientGuardian(Tenant, Child, new GuardianDetails(null, " Anna Demoyan ", "077 123456", GuardianRelationship.Mother), Now);
        Assert.Equal("Anna Demoyan", byName.Name);
        Assert.Equal("+37477123456", byName.Phone);
        Assert.False(byName.IsAuthorityConfirmed);
    }

    [Fact]
    public void Authority_is_confirmed_with_the_document_that_was_checked()
    {
        var guardian = new PatientGuardian(Tenant, Child, new GuardianDetails(null, "Anna", null, GuardianRelationship.Mother), Now);
        var user = Guid.CreateVersion7();

        Assert.Equal(ValidationCodes.Required, Invalid(() => guardian.ConfirmAuthority(" ", user, Now)).Code);
        guardian.ConfirmAuthority("Birth certificate", user, Now);

        Assert.True(guardian.IsAuthorityConfirmed);
        Assert.Equal("Birth certificate", guardian.AuthorityDocument);
        Assert.Equal(user, guardian.AuthorityConfirmedByUserId);
    }

    [Fact]
    public void A_consent_keeps_the_template_version_and_is_revoked_once()
    {
        var user = Guid.CreateVersion7();
        var consent = new PatientConsent(Tenant, Child, ConsentTemplates.PersonalData, ConsentMethod.Paper, null, user, Now);

        Assert.Equal(ConsentTemplates.PersonalData.Version, consent.TemplateVersion);
        Assert.True(consent.IsActive);
        consent.Revoke(user, Now.AddDays(1));
        Assert.False(consent.IsActive);
        Assert.Equal(Now.AddDays(1), consent.RevokedAtUtc);
        Assert.Equal(ValidationCodes.Archived, Invalid(() => consent.Revoke(user, Now.AddDays(2))).Code);
        Assert.Equal(ValidationCodes.Invalid, Invalid(() =>
            _ = new PatientConsent(Tenant, Child, ConsentTemplates.PersonalData, (ConsentMethod)9, null, user, Now)).Code);
    }

    [Fact]
    public void The_personal_data_template_is_a_draft_in_three_languages()
    {
        var template = ConsentTemplates.For(ConsentKind.PersonalData);

        Assert.True(template.IsDraft); // waits for a lawyer
        Assert.Equal(["en", "hy", "ru"], template.Text.Keys.Order());
        Assert.All(template.Text.Values, text => Assert.False(string.IsNullOrWhiteSpace(text)));
    }

    [Fact]
    public void A_note_has_text_up_to_the_limit()
    {
        Assert.Equal(ValidationCodes.Required, Invalid(() => _ = new PatientNote(Tenant, Child, " ", null, Now)).Code);
        Assert.Equal(ValidationCodes.TooLong, Invalid(() =>
            _ = new PatientNote(Tenant, Child, new string('a', PatientNote.TextMaxLength + 1), null, Now)).Code);

        var note = new PatientNote(Tenant, Child, " Prefers mornings ", null, Now);
        note.Edit("Prefers evenings", Now.AddHours(1));

        Assert.Equal("Prefers evenings", note.Text);
        Assert.Equal(Now, note.CreatedAtUtc);
        Assert.Equal(Now.AddHours(1), note.UpdatedAtUtc);
    }
}
