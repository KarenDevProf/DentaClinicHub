using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Patients;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Patients;

/// <summary>Representatives, consents, administrative notes and the activity log of a patient card (task 3.2).</summary>
public sealed class PatientRelationsService(IAppDbContext db, ITenantContext tenantContext, PatientService patients, TimeProvider clock)
{
    private const int ActivityLimit = 200;

    private static readonly string[] Subjects = [nameof(Patient), nameof(PatientGuardian), nameof(PatientConsent), nameof(PatientNote)];

    // ---- Representatives ----

    public async Task<IReadOnlyList<GuardianResponse>> GetGuardiansAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await LoadPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var guardians = await db.PatientGuardians.AsNoTracking().Where(g => g.PatientId == patientId)
            .OrderBy(g => g.CreatedAtUtc).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponsesAsync(guardians, cancellationToken).ConfigureAwait(false);
    }

    public async Task<GuardianResponse> AddGuardianAsync(Guid patientId, SaveGuardianRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var patient = await LoadEditablePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var (today, now) = await patients.TodayAsync(cancellationToken).ConfigureAwait(false);
        if (!patient.IsMinorOn(today))
        {
            throw new DomainValidationException("patient", ValidationCodes.NotMinor, "Only a minor patient (with a birth date) has representatives.");
        }

        var count = await db.PatientGuardians.CountAsync(g => g.PatientId == patientId, cancellationToken).ConfigureAwait(false);
        if (count >= PatientGuardian.MaxPerPatient)
        {
            throw new DomainValidationException("guardians", ValidationCodes.TooMany, "Too many representatives.");
        }

        var guardian = new PatientGuardian(patient.TenantId, patientId, ToDetails(request), now);
        await CheckGuardianCardAsync(guardian, today, cancellationToken).ConfigureAwait(false);
        db.PatientGuardians.Add(guardian);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToResponsesAsync([guardian], cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<GuardianResponse> UpdateGuardianAsync(Guid patientId, Guid guardianId, SaveGuardianRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LoadEditablePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var guardian = await LoadGuardianAsync(patientId, guardianId, cancellationToken).ConfigureAwait(false);
        var (today, _) = await patients.TodayAsync(cancellationToken).ConfigureAwait(false);
        guardian.Update(ToDetails(request));
        await CheckGuardianCardAsync(guardian, today, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToResponsesAsync([guardian], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>The clinic checked a document proving the person may act for the child.</summary>
    public async Task<GuardianResponse> ConfirmAuthorityAsync(
        Guid patientId, Guid guardianId, ConfirmGuardianAuthorityRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LoadEditablePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var guardian = await LoadGuardianAsync(patientId, guardianId, cancellationToken).ConfigureAwait(false);
        guardian.ConfirmAuthority(request.Document, tenantContext.UserId, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToResponsesAsync([guardian], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>Removes the link (audited). A representative who signed a consent stays on that consent's record.</summary>
    public async Task RemoveGuardianAsync(Guid patientId, Guid guardianId, CancellationToken cancellationToken)
    {
        await LoadEditablePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var guardian = await LoadGuardianAsync(patientId, guardianId, cancellationToken).ConfigureAwait(false);
        if (await db.PatientConsents.AnyAsync(c => c.GuardianId == guardianId, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("guardian", ValidationCodes.InUse, "This representative signed a consent; the record must stay.");
        }

        db.PatientGuardians.Remove(guardian);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // ---- Consents ----

    public static IReadOnlyList<ConsentTemplateResponse> GetConsentTemplates() =>
        [.. ConsentTemplates.Current.Select(t => new ConsentTemplateResponse(t.Kind.ToString(), t.Version, t.IsDraft, t.Text))];

    public async Task<IReadOnlyList<ConsentResponse>> GetConsentsAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await LoadPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var consents = await db.PatientConsents.AsNoTracking().Where(c => c.PatientId == patientId)
            .OrderByDescending(c => c.GivenAtUtc).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponsesAsync(consents, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Records a consent on the current template version. An adult signs themselves; for a minor a representative
    /// with confirmed authority signs. An earlier active consent of the same kind is superseded (revoked now).
    /// </summary>
    public async Task<ConsentResponse> RecordConsentAsync(Guid patientId, RecordConsentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var patient = await LoadEditablePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var template = ConsentTemplates.For(ParseEnum<ConsentKind>("kind", request.Kind));
        var method = ParseEnum<ConsentMethod>("method", request.Method);
        var (today, now) = await patients.TodayAsync(cancellationToken).ConfigureAwait(false);

        if (patient.IsMinorOn(today))
        {
            if (request.GuardianId is not { } guardianId)
            {
                throw new DomainValidationException("guardianId", ValidationCodes.GuardianRequired, "A representative signs for a minor.");
            }

            var guardian = await LoadGuardianAsync(patientId, guardianId, cancellationToken).ConfigureAwait(false);
            if (!guardian.IsAuthorityConfirmed)
            {
                throw new DomainValidationException("guardianId", ValidationCodes.AuthorityNotConfirmed, "Confirm the representative's authority first.");
            }
        }
        else if (request.GuardianId is not null)
        {
            throw new DomainValidationException("guardianId", ValidationCodes.Invalid, "An adult patient signs the consent themselves.");
        }

        var previous = await db.PatientConsents
            .Where(c => c.PatientId == patientId && c.Kind == template.Kind && c.RevokedAtUtc == null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var old in previous)
        {
            old.Revoke(tenantContext.UserId, now);
        }

        var consent = new PatientConsent(patient.TenantId, patientId, template, method, request.GuardianId, tenantContext.UserId, now);
        db.PatientConsents.Add(consent);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToResponsesAsync([consent], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>The patient withdrew the consent. The record stays with the time and who registered the withdrawal.</summary>
    public async Task<ConsentResponse> RevokeConsentAsync(Guid patientId, Guid consentId, CancellationToken cancellationToken)
    {
        await LoadPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var consent = await db.PatientConsents.SingleOrDefaultAsync(c => c.Id == consentId && c.PatientId == patientId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        consent.Revoke(tenantContext.UserId, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToResponsesAsync([consent], cancellationToken).ConfigureAwait(false))[0];
    }

    // ---- Notes ----

    public async Task<IReadOnlyList<NoteResponse>> GetNotesAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await LoadPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var notes = await db.PatientNotes.AsNoTracking().Where(n => n.PatientId == patientId && !n.IsRemoved)
            .OrderByDescending(n => n.CreatedAtUtc).ToListAsync(cancellationToken).ConfigureAwait(false);
        var names = await UserNamesAsync(notes.Select(n => n.AuthorUserId), cancellationToken).ConfigureAwait(false);
        return [.. notes.Select(n => ToResponse(n, names))];
    }

    public async Task<NoteResponse> AddNoteAsync(Guid patientId, SaveNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var patient = await LoadEditablePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var note = new PatientNote(patient.TenantId, patientId, request.Text, tenantContext.UserId, clock.GetUtcNow());
        db.PatientNotes.Add(note);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(note, await UserNamesAsync([note.AuthorUserId], cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Only the author edits a note.</summary>
    public async Task<NoteResponse> EditNoteAsync(Guid patientId, Guid noteId, SaveNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LoadEditablePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var note = await LoadNoteAsync(patientId, noteId, cancellationToken).ConfigureAwait(false);
        if (note.AuthorUserId != tenantContext.UserId)
        {
            throw new ForbiddenException("Only the author can edit a note.");
        }

        note.Edit(request.Text, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(note, await UserNamesAsync([note.AuthorUserId], cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The author or someone with Patients.Archive hides a note.</summary>
    public async Task RemoveNoteAsync(Guid patientId, Guid noteId, CancellationToken cancellationToken)
    {
        await LoadPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var note = await LoadNoteAsync(patientId, noteId, cancellationToken).ConfigureAwait(false);
        if (!CanRemove(note))
        {
            throw new ForbiddenException("Only the author or a user who may archive patients can remove a note.");
        }

        note.Remove();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // ---- Activity ----

    /// <summary>
    /// Who changed the card and its related records, newest first. Field names only, never values (the audit log
    /// does not store values).
    /// </summary>
    public async Task<IReadOnlyList<PatientActivityResponse>> GetActivityAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await LoadPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var ids = new List<Guid> { patientId };
        ids.AddRange(await db.PatientGuardians.Where(g => g.PatientId == patientId).Select(g => g.Id).ToListAsync(cancellationToken).ConfigureAwait(false));
        ids.AddRange(await db.PatientConsents.Where(c => c.PatientId == patientId).Select(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false));
        ids.AddRange(await db.PatientNotes.Where(n => n.PatientId == patientId).Select(n => n.Id).ToListAsync(cancellationToken).ConfigureAwait(false));
        var keys = ids.Select(id => id.ToString()).ToList();

        var entries = await db.AuditLog.AsNoTracking()
            .Where(a => a.EntityId != null && keys.Contains(a.EntityId) && Subjects.Contains(a.EntityType))
            .OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id)
            .Take(ActivityLimit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var names = await UserNamesAsync(entries.Select(e => e.UserId), cancellationToken).ConfigureAwait(false);
        return [.. entries.Select(e => new PatientActivityResponse(
            e.OccurredAtUtc,
            e.EntityType,
            e.Action,
            e.ChangedProperties is null ? [] : [.. e.ChangedProperties.Split(',').Where(f => f is not ("RowVersion" or "SearchKey" or "PhoneDigits" or "UpdatedAtUtc"))],
            e.UserId is { } u && names.TryGetValue(u, out var n) ? n : null))];
    }

    // ---- Helpers ----

    private async Task<Patient> LoadPatientAsync(Guid patientId, CancellationToken cancellationToken) =>
        await db.Patients.SingleOrDefaultAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private async Task<Patient> LoadEditablePatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var patient = await LoadPatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        return patient.IsArchived
            ? throw new DomainValidationException("patient", ValidationCodes.Archived, "The card is archived; restore it first.")
            : patient;
    }

    private async Task<PatientGuardian> LoadGuardianAsync(Guid patientId, Guid guardianId, CancellationToken cancellationToken) =>
        await db.PatientGuardians.SingleOrDefaultAsync(g => g.Id == guardianId && g.PatientId == patientId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private async Task<PatientNote> LoadNoteAsync(Guid patientId, Guid noteId, CancellationToken cancellationToken) =>
        await db.PatientNotes.SingleOrDefaultAsync(n => n.Id == noteId && n.PatientId == patientId && !n.IsRemoved, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    /// <summary>A representative's own card must be in this clinic (the tenant filter hides others), adult, and not repeated.</summary>
    private async Task CheckGuardianCardAsync(PatientGuardian guardian, DateOnly today, CancellationToken cancellationToken)
    {
        if (guardian.GuardianPatientId is not { } cardId)
        {
            return;
        }

        var card = await db.Patients.AsNoTracking().SingleOrDefaultAsync(p => p.Id == cardId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainValidationException("guardianPatientId", ValidationCodes.Invalid, "Unknown patient card.");
        if (card.IsMinorOn(today))
        {
            throw new DomainValidationException("guardianPatientId", ValidationCodes.GuardianMinor, "A representative must be an adult.");
        }

        if (await db.PatientGuardians.AnyAsync(
                g => g.PatientId == guardian.PatientId && g.GuardianPatientId == cardId && g.Id != guardian.Id, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("guardianPatientId", ValidationCodes.Duplicate, "This person is already a representative.");
        }
    }

    private bool CanRemove(PatientNote note) =>
        note.AuthorUserId == tenantContext.UserId || tenantContext.HasPermission(Permissions.PatientsArchive);

    private NoteResponse ToResponse(PatientNote n, IReadOnlyDictionary<Guid, string> names) => new(
        n.Id, n.Text, n.AuthorUserId is { } a && names.TryGetValue(a, out var name) ? name : null, n.CreatedAtUtc, n.UpdatedAtUtc,
        n.AuthorUserId == tenantContext.UserId, CanRemove(n));

    private async Task<IReadOnlyList<GuardianResponse>> ToResponsesAsync(IReadOnlyList<PatientGuardian> guardians, CancellationToken cancellationToken)
    {
        var cardIds = guardians.Where(g => g.GuardianPatientId is not null).Select(g => g.GuardianPatientId!.Value).ToList();
        var cards = await db.Patients.AsNoTracking().Where(p => cardIds.Contains(p.Id))
            .Select(p => new { p.Id, p.PatientNumber, p.LastName, p.FirstName, p.Phone })
            .ToDictionaryAsync(p => p.Id, cancellationToken).ConfigureAwait(false);
        return [.. guardians.Select(g =>
        {
            var card = g.GuardianPatientId is { } id && cards.TryGetValue(id, out var c) ? c : null;
            return new GuardianResponse(
                g.Id, g.GuardianPatientId, card?.PatientNumber, card is null ? g.Name ?? string.Empty : $"{card.LastName} {card.FirstName}",
                g.Phone ?? card?.Phone, g.Relationship.ToString(), g.AuthorityDocument, g.AuthorityConfirmedAtUtc, g.IsAuthorityConfirmed);
        })];
    }

    private async Task<IReadOnlyList<ConsentResponse>> ToResponsesAsync(IReadOnlyList<PatientConsent> consents, CancellationToken cancellationToken)
    {
        var guardianIds = consents.Where(c => c.GuardianId is not null).Select(c => c.GuardianId!.Value).Distinct().ToList();
        var guardians = await db.PatientGuardians.AsNoTracking().Where(g => guardianIds.Contains(g.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var guardianNames = (await ToResponsesAsync(guardians, cancellationToken).ConfigureAwait(false)).ToDictionary(g => g.Id, g => g.DisplayName);
        var users = await UserNamesAsync(consents.SelectMany(c => new[] { c.RecordedByUserId, c.RevokedByUserId }), cancellationToken).ConfigureAwait(false);
        string? Name(Guid? id) => id is { } u && users.TryGetValue(u, out var n) ? n : null;
        return [.. consents.Select(c => new ConsentResponse(
            c.Id,
            c.Kind.ToString(),
            c.TemplateVersion,
            c.TemplateVersion == ConsentTemplates.For(c.Kind).Version,
            c.Method.ToString(),
            c.GuardianId,
            c.GuardianId is { } g ? guardianNames.GetValueOrDefault(g, string.Empty) : null,
            Name(c.RecordedByUserId),
            c.GivenAtUtc,
            c.RevokedAtUtc,
            Name(c.RevokedByUserId),
            c.IsActive))];
    }

    private async Task<IReadOnlyDictionary<Guid, string>> UserNamesAsync(IEnumerable<Guid?> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Where(u => u is not null).Select(u => u!.Value).Distinct().ToList();
        return ids.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
    }

    private static GuardianDetails ToDetails(SaveGuardianRequest r) =>
        new(r.GuardianPatientId, r.Name, r.Phone, ParseEnum<GuardianRelationship>("relationship", r.Relationship));

    private static T ParseEnum<T>(string field, string? value)
        where T : struct, Enum =>
        !string.IsNullOrWhiteSpace(value) && !int.TryParse(value, out _) && Enum.TryParse<T>(value, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new DomainValidationException(field, ValidationCodes.Invalid, $"Unknown {field}.");
}
