using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinical;

namespace DentaClinicHub.UnitTests.Clinical;

public sealed class ClinicalNoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    private static ClinicalNote NewNote() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now);

    private static ClinicalNoteContent Text(string complaints) => new(complaints, null, null, null);

    [Fact]
    public void Blank_sections_are_empty_and_text_is_trimmed()
    {
        var content = new ClinicalNoteContent("  ", null, " Caries 36 ", "");

        Assert.Null(content.Complaints);
        Assert.Equal("Caries 36", content.Examination);
        Assert.False(content.IsEmpty);
        Assert.True(new ClinicalNoteContent(" ", null, null, null).IsEmpty);
    }

    [Fact]
    public void A_section_longer_than_the_limit_is_refused()
    {
        var error = Assert.Throws<DomainValidationException>(() => new ClinicalNoteContent(null, new string('a', 4001), null, null));

        Assert.Equal("historyOfPresentIllness", error.Field);
    }

    [Fact]
    public void Each_draft_save_raises_the_version_and_finalizing_makes_revision_one()
    {
        var note = NewNote();
        note.SaveDraft("p1", Now);
        note.SaveDraft("p2", Now);
        var userId = Guid.NewGuid();

        var revision = note.Finalize(Text("Pain"), "p2", userId, Now.AddMinutes(5));

        Assert.Equal(2, note.DraftVersion);
        Assert.Equal(ClinicalNoteStatus.Finalized, note.Status);
        Assert.Null(note.ProtectedDraft);
        Assert.Equal(userId, note.FinalizedByUserId);
        Assert.Equal(1, revision.Number);
        Assert.Null(revision.Reason);
    }

    [Fact]
    public void An_empty_note_is_not_finalized()
    {
        var error = Assert.Throws<DomainValidationException>(() => NewNote().Finalize(Text(" "), "p", null, Now));

        Assert.Equal("note", error.Field);
    }

    [Fact]
    public void A_final_note_is_not_edited_or_finalized_again()
    {
        var note = NewNote();
        note.Finalize(Text("Pain"), "p", null, Now);

        Assert.Equal(ValidationCodes.InvalidTransition, Assert.Throws<DomainValidationException>(() => note.SaveDraft("x", Now)).Code);
        Assert.Equal(ValidationCodes.InvalidTransition, Assert.Throws<DomainValidationException>(() => note.Finalize(Text("x"), "x", null, Now)).Code);
    }

    [Fact]
    public void A_correction_needs_a_reason_and_adds_a_revision()
    {
        var note = NewNote();
        Assert.Equal(ValidationCodes.InvalidTransition,
            Assert.Throws<DomainValidationException>(() => note.Amend(Text("x"), "x", "Typo", null, Now)).Code); // a draft is just edited
        note.Finalize(Text("Pain"), "p", null, Now);

        Assert.Equal("reason", Assert.Throws<DomainValidationException>(() => note.Amend(Text("Pain 36"), "p", " ", null, Now)).Field);
        var second = note.Amend(Text("Pain 36"), "p2", "Wrong tooth", null, Now);
        var third = note.Amend(Text("Pain 37"), "p3", "Wrong tooth again", null, Now);

        Assert.Equal(ClinicalNoteStatus.Amended, note.Status);
        Assert.Equal([2, 3], new[] { second.Number, third.Number });
        Assert.Equal("Wrong tooth", second.Reason);
        Assert.Equal(3, note.RevisionCount);
    }

    [Fact]
    public void An_encounter_is_completed_once()
    {
        var encounter = new Encounter(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now);
        Assert.Equal(EncounterStatus.Open, encounter.Status);

        encounter.Complete(Now.AddMinutes(30));

        Assert.Equal(EncounterStatus.Completed, encounter.Status);
        Assert.Equal(Now.AddMinutes(30), encounter.CompletedAtUtc);
        Assert.Throws<DomainValidationException>(() => encounter.Complete(Now.AddMinutes(31)));
    }
}
