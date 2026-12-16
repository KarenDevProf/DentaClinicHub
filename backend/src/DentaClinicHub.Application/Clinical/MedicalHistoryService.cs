using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Clinical;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinical;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Clinical;

/// <summary>
/// The patient's medical history (task 4.1, ADR 0023): versions are only added, the content is encrypted, and every read
/// of medical data is written to the clinic's audit log (who and when, never the content).
/// </summary>
public sealed class MedicalHistoryService(
    IAppDbContext db,
    ITenantContext tenantContext,
    IPatientDataProtector protector,
    IResourceLocks locks,
    TimeProvider clock)
{
    public const string AuditEntityType = "MedicalHistory";

    private static readonly MedicalHistory Empty = new(null, false, null, null, null, PregnancyStatus.Unknown, null);

    public async Task<MedicalHistoryResponse> GetAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var latest = await db.MedicalHistoryRevisions.AsNoTracking().Where(r => r.PatientId == patientId)
            .OrderByDescending(r => r.Version).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        await AuditReadAsync(patientId, "Viewed", cancellationToken).ConfigureAwait(false);
        return latest is null
            ? ToResponse(0, Empty, null, null)
            : (await ToResponsesAsync([latest], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>All versions, newest first.</summary>
    public async Task<IReadOnlyList<MedicalHistoryResponse>> GetVersionsAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var revisions = await db.MedicalHistoryRevisions.AsNoTracking().Where(r => r.PatientId == patientId)
            .OrderByDescending(r => r.Version).ToListAsync(cancellationToken).ConfigureAwait(false);
        await AuditReadAsync(patientId, "VersionsViewed", cancellationToken).ConfigureAwait(false);
        return await ToResponsesAsync(revisions, cancellationToken).ConfigureAwait(false);
    }

    public async Task<MedicalAlertsResponse> GetAlertsAsync(Guid patientId, CancellationToken cancellationToken)
    {
        await EnsurePatientAsync(patientId, cancellationToken).ConfigureAwait(false);
        var latest = await db.MedicalHistoryRevisions.AsNoTracking().Where(r => r.PatientId == patientId)
            .OrderByDescending(r => r.Version).Select(r => r.ProtectedContent).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        await AuditReadAsync(patientId, "AlertsViewed", cancellationToken).ConfigureAwait(false);
        return latest is null
            ? new MedicalAlertsResponse(false, [])
            : new MedicalAlertsResponse(true, [.. Read(latest).Alerts().Select(a => new MedicalAlertDto(a.Kind, a.Text))]);
    }

    /// <summary>Adds a version on top of <see cref="SaveMedicalHistoryRequest.BasedOnVersion"/>; one save per patient at a time.</summary>
    public async Task<MedicalHistoryResponse> SaveAsync(Guid patientId, SaveMedicalHistoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");
        var history = new MedicalHistory(
            request.Allergies,
            request.NoKnownAllergies,
            request.ChronicConditions,
            request.Medications,
            request.Contraindications,
            Enum.TryParse<PregnancyStatus>(request.Pregnancy, ignoreCase: false, out var pregnancy) && Enum.IsDefined(pregnancy)
                ? pregnancy
                : throw new DomainValidationException("pregnancy", ValidationCodes.Invalid, "Unknown pregnancy status."),
            request.Notes);

        var revision = await locks.RunLockedAsync([LockKeys.MedicalHistory(tenantId, patientId)], async ct =>
        {
            var patient = await LoadPatientAsync(patientId, ct).ConfigureAwait(false);
            if (patient.IsArchived)
            {
                throw new DomainValidationException("patient", ValidationCodes.Archived, "The card is archived; restore it first.");
            }

            var current = await db.MedicalHistoryRevisions.Where(r => r.PatientId == patientId)
                .MaxAsync(r => (int?)r.Version, ct).ConfigureAwait(false) ?? 0;
            if (current != request.BasedOnVersion)
            {
                throw new DbUpdateConcurrencyException("The medical history was changed by someone else.");
            }

            var added = new MedicalHistoryRevision(tenantId, patientId, current + 1, Write(history), tenantContext.UserId, clock.GetUtcNow());
            db.MedicalHistoryRevisions.Add(added);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return added;
        }, cancellationToken).ConfigureAwait(false);

        return (await ToResponsesAsync([revision], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>Reading medical data is an audited action (spec 22): who, when, which card; never the content.</summary>
    private async Task AuditReadAsync(Guid patientId, string action, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("No tenant context.");
        db.AuditLog.Add(new AuditLogEntry(tenantId, tenantContext.UserId, action, AuditEntityType, patientId.ToString(),
            clock.GetUtcNow(), System.Diagnostics.Activity.Current?.TraceId.ToString(), null));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsurePatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (!await db.Patients.AnyAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }
    }

    private async Task<Patient> LoadPatientAsync(Guid patientId, CancellationToken cancellationToken) =>
        await db.Patients.SingleOrDefaultAsync(p => p.Id == patientId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private async Task<IReadOnlyList<MedicalHistoryResponse>> ToResponsesAsync(IReadOnlyList<MedicalHistoryRevision> revisions, CancellationToken cancellationToken)
    {
        var ids = revisions.Where(r => r.AuthorUserId is not null).Select(r => r.AuthorUserId!.Value).Distinct().ToList();
        var names = ids.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        return [.. revisions.Select(r => ToResponse(r.Version, Read(r.ProtectedContent), r.CreatedAtUtc,
            r.AuthorUserId is { } author && names.TryGetValue(author, out var name) ? name : null))];
    }

    private static MedicalHistoryResponse ToResponse(int version, MedicalHistory h, DateTimeOffset? savedAt, string? savedBy) =>
        new(version, h.Allergies, h.NoKnownAllergies, h.ChronicConditions, h.Medications, h.Contraindications, h.Pregnancy.ToString(), h.Notes,
            [.. h.Alerts().Select(a => new MedicalAlertDto(a.Kind, a.Text))], savedAt, savedBy);

    private string Write(MedicalHistory h) => protector.Protect(JsonSerializer.Serialize(
        new Stored(h.Allergies, h.NoKnownAllergies, h.ChronicConditions, h.Medications, h.Contraindications, h.Pregnancy, h.Notes)));

    private MedicalHistory Read(string protectedContent)
    {
        var s = JsonSerializer.Deserialize<Stored>(protector.Unprotect(protectedContent))
            ?? throw new InvalidOperationException("Empty medical history version.");
        return new MedicalHistory(s.Allergies, s.NoKnownAllergies, s.ChronicConditions, s.Medications, s.Contraindications, s.Pregnancy, s.Notes);
    }

    /// <summary>The stored shape (encrypted as a whole); new fields must be optional so old versions still read.</summary>
    private sealed record Stored(
        string? Allergies,
        bool NoKnownAllergies,
        string? ChronicConditions,
        string? Medications,
        string? Contraindications,
        PregnancyStatus Pregnancy,
        string? Notes);
}
