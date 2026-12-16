using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Scheduling;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Clinical;

/// <summary>
/// The doctor's visit (task 4.2, ADR 0024): "Start visit" opens an encounter with a draft note, the note is finalized
/// and then only corrected by revisions with a reason, "Complete visit" needs a final note. Appointment status changes go
/// through the booking service, so the status history, recall events and permissions stay in one place.
/// </summary>
public sealed class EncounterService(
    IAppDbContext db,
    ITenantContext tenantContext,
    IPatientDataProtector protector,
    BookingService booking,
    TimeProvider clock)
{
    public const string AuditEntityType = "Encounter";

    /// <summary>Arrived → InProgress and a new encounter with an empty draft, in one save. Repeating it is harmless.</summary>
    public async Task<AppointmentResponse> StartAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var appointment = await db.Appointments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == appointmentId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        if (await db.Encounters.AnyAsync(e => e.AppointmentId == appointmentId, cancellationToken).ConfigureAwait(false))
        {
            // Already started: the same answer again; a completed visit is not started twice.
            return appointment.Status == AppointmentStatus.InProgress
                ? await booking.GetAsync(appointmentId, cancellationToken).ConfigureAwait(false)
                : throw new DomainValidationException("status", ValidationCodes.InvalidTransition, $"{appointment.Status} cannot become InProgress.");
        }

        var patientId = appointment.PatientId
            ?? throw new DomainValidationException("patientId", ValidationCodes.Required, "Link a patient card before the visit.");
        var now = clock.GetUtcNow();
        var encounter = new Encounter(appointment.TenantId, appointment.Id, patientId, appointment.DoctorId, appointment.BranchId, now);
        db.Encounters.Add(encounter);
        db.ClinicalNotes.Add(new ClinicalNote(appointment.TenantId, encounter.Id, patientId, now));

        // Validates Arrived → InProgress and saves the encounter with the status change.
        return await booking.ChangeStatusAsync(appointmentId, AppointmentStatus.InProgress, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>InProgress → Completed; the clinical note must be final first.</summary>
    public async Task<AppointmentResponse> CompleteAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        if (!await db.Appointments.AnyAsync(a => a.Id == appointmentId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }

        var encounter = await db.Encounters.SingleOrDefaultAsync(e => e.AppointmentId == appointmentId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainValidationException("encounter", ValidationCodes.NotStarted, "Start the visit before completing it.");
        var note = await db.ClinicalNotes.AsNoTracking().SingleAsync(n => n.EncounterId == encounter.Id, cancellationToken).ConfigureAwait(false);
        if (!note.IsFinal)
        {
            throw new DomainValidationException("note", ValidationCodes.NotFinalized, "Finalize the clinical note before completing the visit.");
        }

        encounter.Complete(clock.GetUtcNow());
        return await booking.ChangeStatusAsync(appointmentId, AppointmentStatus.Completed, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<EncounterResponse> GetAsync(Guid encounterId, CancellationToken cancellationToken)
    {
        var encounter = await db.Encounters.AsNoTracking().SingleOrDefaultAsync(e => e.Id == encounterId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        var response = await ToResponseAsync(encounter, cancellationToken).ConfigureAwait(false);
        await AuditReadAsync(encounter.Id, cancellationToken).ConfigureAwait(false);
        return response;
    }

    /// <summary>The patient's visits, newest first, without clinical text.</summary>
    public async Task<IReadOnlyList<EncounterListItem>> ListForPatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }

        var rows = await (from e in db.Encounters.AsNoTracking()
                          join n in db.ClinicalNotes.AsNoTracking() on e.Id equals n.EncounterId
                          join m in db.Memberships.AsNoTracking() on e.DoctorId equals m.Id
                          join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                          where e.PatientId == patientId
                          orderby e.StartedAtUtc descending
                          select new { e.Id, e.AppointmentId, u.DisplayName, e.StartedAtUtc, e.CompletedAtUtc, e.Status, NoteStatus = n.Status })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new EncounterListItem(r.Id, r.AppointmentId, r.DisplayName, r.StartedAtUtc, r.CompletedAtUtc, r.Status.ToString(), r.NoteStatus.ToString()))];
    }

    public async Task<EncounterResponse> SaveDraftAsync(Guid encounterId, SaveClinicalNoteDraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (encounter, note) = await LoadAsync(encounterId, cancellationToken).ConfigureAwait(false);
        var content = ToContent(request.Sections);
        EnsureVersion(note, request.BasedOnVersion);
        note.SaveDraft(Protect(content), clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(encounter, cancellationToken).ConfigureAwait(false);
    }

    public async Task<EncounterResponse> FinalizeAsync(Guid encounterId, FinalizeClinicalNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (encounter, note) = await LoadAsync(encounterId, cancellationToken).ConfigureAwait(false);
        EnsureVersion(note, request.BasedOnVersion);
        var draft = note.ProtectedDraft;
        var content = draft is null ? ToContent(null) : Read(draft);
        db.ClinicalNoteRevisions.Add(note.Finalize(content, draft ?? Protect(content), tenantContext.UserId, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(encounter, cancellationToken).ConfigureAwait(false);
    }

    public async Task<EncounterResponse> AmendAsync(Guid encounterId, AmendClinicalNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (encounter, note) = await LoadAsync(encounterId, cancellationToken).ConfigureAwait(false);
        var content = ToContent(request.Sections);
        db.ClinicalNoteRevisions.Add(note.Amend(content, Protect(content), request.Reason, tenantContext.UserId, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponseAsync(encounter, cancellationToken).ConfigureAwait(false);
    }

    private static void EnsureVersion(ClinicalNote note, int basedOn)
    {
        if (!note.IsFinal && note.DraftVersion != basedOn)
        {
            throw new DbUpdateConcurrencyException("The draft was changed by someone else.");
        }
    }

    private async Task<(Encounter Encounter, ClinicalNote Note)> LoadAsync(Guid encounterId, CancellationToken cancellationToken)
    {
        var encounter = await db.Encounters.SingleOrDefaultAsync(e => e.Id == encounterId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        var note = await db.ClinicalNotes.SingleAsync(n => n.EncounterId == encounterId, cancellationToken).ConfigureAwait(false);
        return (encounter, note);
    }

    /// <summary>Opening a visit with its note is a read of medical data (spec 22): who and when, never the text.</summary>
    private async Task AuditReadAsync(Guid encounterId, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");
        db.AuditLog.Add(new AuditLogEntry(tenantId, tenantContext.UserId, "Viewed", AuditEntityType, encounterId.ToString(),
            clock.GetUtcNow(), System.Diagnostics.Activity.Current?.TraceId.ToString(), null));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<EncounterResponse> ToResponseAsync(Encounter e, CancellationToken cancellationToken)
    {
        var note = await db.ClinicalNotes.AsNoTracking().SingleAsync(n => n.EncounterId == e.Id, cancellationToken).ConfigureAwait(false);
        var revisions = await db.ClinicalNoteRevisions.AsNoTracking().Where(r => r.NoteId == note.Id)
            .OrderByDescending(r => r.Number).ToListAsync(cancellationToken).ConfigureAwait(false);
        var appointment = await db.Appointments.AsNoTracking().Where(a => a.Id == e.AppointmentId)
            .Select(a => new { a.StartAtUtc }).SingleAsync(cancellationToken).ConfigureAwait(false);
        var patient = await db.Patients.AsNoTracking().Where(p => p.Id == e.PatientId)
            .Select(p => new { p.PatientNumber, Name = p.LastName + " " + p.FirstName }).SingleAsync(cancellationToken).ConfigureAwait(false);
        var doctorUser = await db.Memberships.AsNoTracking().Where(m => m.Id == e.DoctorId).Select(m => m.UserId).SingleAsync(cancellationToken).ConfigureAwait(false);
        var userIds = revisions.Select(r => r.AuthorUserId).Append(note.FinalizedByUserId).Append(doctorUser)
            .Where(u => u is not null).Select(u => u!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        string? Name(Guid? id) => id is { } v && names.TryGetValue(v, out var n) ? n : null;

        var current = note.IsFinal
            ? ToSections(Read(revisions[0].ProtectedContent))
            : note.ProtectedDraft is { } draft ? ToSections(Read(draft)) : new ClinicalNoteSections(null, null, null, null);
        var noteResponse = new ClinicalNoteResponse(
            note.Status.ToString(),
            note.DraftVersion,
            current,
            note.FinalizedAtUtc,
            Name(note.FinalizedByUserId),
            [.. revisions.Select(r => new ClinicalNoteRevisionDto(r.Number, ToSections(Read(r.ProtectedContent)), r.Reason, Name(r.AuthorUserId), r.CreatedAtUtc))]);
        return new EncounterResponse(e.Id, e.AppointmentId, e.PatientId, patient.PatientNumber, patient.Name, e.DoctorId, Name(doctorUser) ?? string.Empty,
            appointment.StartAtUtc, e.StartedAtUtc, e.CompletedAtUtc, e.Status.ToString(), noteResponse);
    }

    private static ClinicalNoteContent ToContent(ClinicalNoteSections? s) =>
        new(s?.Complaints, s?.HistoryOfPresentIllness, s?.Examination, s?.Recommendations);

    private static ClinicalNoteSections ToSections(ClinicalNoteContent c) =>
        new(c.Complaints, c.HistoryOfPresentIllness, c.Examination, c.Recommendations);

    private string Protect(ClinicalNoteContent c) => protector.Protect(JsonSerializer.Serialize(ToSections(c)));

    private ClinicalNoteContent Read(string protectedContent) => ToContent(JsonSerializer.Deserialize<ClinicalNoteSections>(protector.Unprotect(protectedContent)));
}
