using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinical;

public enum ClinicalNoteStatus
{
    Draft = 0,
    Finalized = 1,
    Amended = 2,
}

/// <summary>What the doctor writes on a visit (spec 15): complaints, history of the present illness, examination, recommendations.</summary>
public sealed record ClinicalNoteContent
{
    public const int SectionMaxLength = 4000;

    public ClinicalNoteContent(string? complaints, string? historyOfPresentIllness, string? examination, string? recommendations)
    {
        Complaints = FieldRules.Optional("complaints", complaints, SectionMaxLength);
        HistoryOfPresentIllness = FieldRules.Optional("historyOfPresentIllness", historyOfPresentIllness, SectionMaxLength);
        Examination = FieldRules.Optional("examination", examination, SectionMaxLength);
        Recommendations = FieldRules.Optional("recommendations", recommendations, SectionMaxLength);
    }

    public string? Complaints { get; }

    public string? HistoryOfPresentIllness { get; }

    public string? Examination { get; }

    public string? Recommendations { get; }

    public bool IsEmpty => Complaints is null && HistoryOfPresentIllness is null && Examination is null && Recommendations is null;
}

/// <summary>
/// The clinical note of an encounter: Draft (edited freely, versioned against lost updates) → Finalized → Amended.
/// After finalization the text is never changed: each correction is a new <see cref="ClinicalNoteRevision"/> with
/// author, time and reason (spec 15). Contents are encrypted by the application; the entity holds opaque strings.
/// </summary>
public sealed class ClinicalNote : Entity, ITenantOwned, IAuditable
{
    public const int ReasonMaxLength = 500;

    private ClinicalNote()
    {
    }

    public ClinicalNote(Guid tenantId, Guid encounterId, Guid patientId, DateTimeOffset nowUtc)
    {
        TenantId = tenantId;
        EncounterId = encounterId;
        PatientId = patientId;
        Status = ClinicalNoteStatus.Draft;
        CreatedAtUtc = UpdatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid EncounterId { get; private set; }

    public Guid PatientId { get; private set; }

    public ClinicalNoteStatus Status { get; private set; }

    /// <summary>The encrypted draft; null when nothing was typed yet and after finalization.</summary>
    public string? ProtectedDraft { get; private set; }

    /// <summary>Grows with every draft save; a save based on an older number is refused (409).</summary>
    public int DraftVersion { get; private set; }

    /// <summary>Number of the latest revision; 0 while a draft.</summary>
    public int RevisionCount { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public DateTimeOffset? FinalizedAtUtc { get; private set; }

    public Guid? FinalizedByUserId { get; private set; }

    public bool IsFinal => Status != ClinicalNoteStatus.Draft;

    public void SaveDraft(string protectedDraft, DateTimeOffset nowUtc)
    {
        EnsureDraft();
        ProtectedDraft = protectedDraft;
        DraftVersion++;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>The draft becomes revision 1 and can no longer be edited.</summary>
    public ClinicalNoteRevision Finalize(ClinicalNoteContent content, string protectedContent, Guid? userId, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(content);
        EnsureDraft();
        if (content.IsEmpty)
        {
            throw new DomainValidationException("note", ValidationCodes.Required, "An empty note cannot be finalized.");
        }

        Status = ClinicalNoteStatus.Finalized;
        ProtectedDraft = null;
        FinalizedAtUtc = UpdatedAtUtc = nowUtc;
        FinalizedByUserId = userId;
        RevisionCount = 1;
        return new ClinicalNoteRevision(TenantId, Id, RevisionCount, protectedContent, null, userId, nowUtc);
    }

    /// <summary>A correction of a final note: a new revision with a reason; earlier revisions stay.</summary>
    public ClinicalNoteRevision Amend(ClinicalNoteContent content, string protectedContent, string? reason, Guid? userId, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!IsFinal)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "A draft is edited, not amended.");
        }

        var why = FieldRules.Required("reason", reason, ReasonMaxLength);
        if (content.IsEmpty)
        {
            throw new DomainValidationException("note", ValidationCodes.Required, "A note cannot be amended to empty.");
        }

        Status = ClinicalNoteStatus.Amended;
        RevisionCount++;
        UpdatedAtUtc = nowUtc;
        return new ClinicalNoteRevision(TenantId, Id, RevisionCount, protectedContent, why, userId, nowUtc);
    }

    private void EnsureDraft()
    {
        if (IsFinal)
        {
            throw new DomainValidationException("status", ValidationCodes.InvalidTransition, "The note is final; add a revision with a reason.");
        }
    }
}

/// <summary>One final text of a clinical note: revision 1 is the finalized note, later ones are corrections with a reason.</summary>
public sealed class ClinicalNoteRevision : Entity, ITenantOwned, IAuditable
{
    private ClinicalNoteRevision()
    {
        ProtectedContent = string.Empty;
    }

    internal ClinicalNoteRevision(Guid tenantId, Guid noteId, int number, string protectedContent, string? reason, Guid? authorUserId, DateTimeOffset nowUtc)
    {
        ArgumentException.ThrowIfNullOrEmpty(protectedContent);
        TenantId = tenantId;
        NoteId = noteId;
        Number = number;
        ProtectedContent = protectedContent;
        Reason = reason;
        AuthorUserId = authorUserId;
        CreatedAtUtc = nowUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid NoteId { get; private set; }

    public int Number { get; private set; }

    public string ProtectedContent { get; private set; }

    public string? Reason { get; private set; }

    public Guid? AuthorUserId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
}
