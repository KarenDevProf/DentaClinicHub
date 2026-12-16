using DentaClinicHub.Application.Common;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.DataImport;

/// <summary>
/// Patient rows. Each row is checked by the same domain rules as the card form. Duplicates (ADR 0020):
/// the same name (any script, <see cref="NameSearch"/>) and birth date as a card or an earlier row is a duplicate and is
/// never imported; the same phone is only a possible duplicate (families share phones), imported if the user ticks it;
/// a row created by an earlier import is "already imported", so loading the same file again creates nothing.
/// </summary>
internal sealed class PatientImportHandler(
    IAppDbContext db, ITenantCounters counters, Guid tenantId, DateOnly today, DateTimeOffset now) : IImportRowHandler
{
    private const int MaxCandidates = 20_000;

    public async Task<IReadOnlyList<ImportRowResult>> EvaluateAsync(
        IReadOnlyList<ImportRow> rows, IReadOnlyDictionary<string, int> mapping, CancellationToken cancellationToken)
    {
        var results = rows.Select(r => Parse(r, mapping)).ToList();
        var valid = results.Where(r => r.Plan is PatientPlan).Select(r => (PatientPlan)r.Plan!).ToList();

        var dates = valid.Where(p => p.Details.DateOfBirth != null).Select(p => p.Details.DateOfBirth).Distinct().ToList();
        var phones = valid.Where(p => p.PhoneDigits != null).Select(p => p.PhoneDigits).Distinct().ToList();
        var candidates = dates.Count + phones.Count == 0
            ? []
            : await db.Patients.AsNoTracking()
                .Where(p => dates.Contains(p.DateOfBirth) || phones.Contains(p.PhoneDigits))
                .OrderBy(p => p.PatientNumber).Take(MaxCandidates)
                .Select(p => new Candidate(p.Id, p.PatientNumber, p.LastName + " " + p.FirstName, p.DateOfBirth, p.SearchKey, p.PhoneDigits))
                .ToListAsync(cancellationToken).ConfigureAwait(false);

        var fingerprints = results.Where(r => r.Fingerprint != null).Select(r => r.Fingerprint).Distinct().ToList();
        var imported = await ImportedAsync(db, fingerprints, cancellationToken).ConfigureAwait(false);

        var earlier = new List<(ImportRowResult Row, PatientPlan Plan)>();
        foreach (var result in results)
        {
            if (result.Plan is not PatientPlan plan)
            {
                continue;
            }

            if (imported.Contains(result.Fingerprint!))
            {
                result.MarkDuplicate(ImportRowResult.AlreadyImported, null, null, null);
            }
            else if (candidates.FirstOrDefault(c => plan.Details.DateOfBirth != null && c.DateOfBirth == plan.Details.DateOfBirth
                         && c.SearchKey.Contains(plan.FirstKey, StringComparison.Ordinal) && c.SearchKey.Contains(plan.LastKey, StringComparison.Ordinal)) is { } same)
            {
                result.MarkDuplicate(ImportRowResult.Duplicate, same.Id, Label(same), null);
            }
            else if (earlier.FirstOrDefault(e => e.Row.Fingerprint == result.Fingerprint
                         || (plan.Details.DateOfBirth != null && e.Plan.Details.DateOfBirth == plan.Details.DateOfBirth
                             && e.Plan.FirstKey == plan.FirstKey && e.Plan.LastKey == plan.LastKey)) is { Row: not null } sameRow)
            {
                result.MarkDuplicate(ImportRowResult.Duplicate, null, null, sameRow.Row.Row.RowNumber);
            }
            else if (plan.PhoneDigits != null && candidates.FirstOrDefault(c => c.PhoneDigits == plan.PhoneDigits) is { } samePhone)
            {
                result.MarkDuplicate(ImportRowResult.PossibleDuplicate, samePhone.Id, Label(samePhone), null);
            }
            else if (plan.PhoneDigits != null && earlier.FirstOrDefault(e => e.Plan.PhoneDigits == plan.PhoneDigits) is { Row: not null } samePhoneRow)
            {
                result.MarkDuplicate(ImportRowResult.PossibleDuplicate, null, null, samePhoneRow.Row.Row.RowNumber);
            }

            if (result.Status is ImportRowResult.Ok or ImportRowResult.PossibleDuplicate)
            {
                earlier.Add((result, plan));
            }
        }

        return results;
    }

    public async Task<Guid> CreateAsync(ImportRowResult row, CancellationToken cancellationToken)
    {
        var plan = (PatientPlan)row.Plan!;
        var number = await counters.NextAsync(tenantId, TenantCounter.PatientNumber, cancellationToken).ConfigureAwait(false);
        var patient = new Patient(tenantId, number, plan.Details, today, now);
        db.Patients.Add(patient);
        return patient.Id;
    }

    internal static async Task<HashSet<string>> ImportedAsync(IAppDbContext db, List<string?> fingerprints, CancellationToken cancellationToken) =>
        fingerprints.Count == 0
            ? []
            : (await db.ImportRows.AsNoTracking()
                .Where(r => r.Outcome == ImportRowOutcome.Created && fingerprints.Contains(r.Fingerprint))
                .Select(r => r.Fingerprint!)
                .ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

    private static string Label(Candidate c) => $"№{c.PatientNumber} {c.Name}";

    private ImportRowResult Parse(ImportRow row, IReadOnlyDictionary<string, int> mapping)
    {
        var values = ImportCells.Values(row, ImportFields.Patients, mapping);
        var result = new ImportRowResult(row, values);
        string? V(string key) => ImportCells.Value(values, key);

        if (!ImportValues.TryDate(V("dateOfBirth"), out var dateOfBirth))
        {
            result.AddIssue("dateOfBirth", ValidationCodes.Invalid);
        }

        if (!ImportValues.TryGender(V("gender"), out var gender))
        {
            result.AddIssue("gender", ValidationCodes.Invalid);
        }

        if (!ImportValues.TryLanguage(V("preferredLanguage"), out var language))
        {
            result.AddIssue("preferredLanguage", ValidationCodes.Invalid);
        }

        var details = new PatientDetails(
            V("firstName") ?? string.Empty, V("lastName") ?? string.Empty, V("middleName"), dateOfBirth, gender,
            V("phone"), V("email"), V("address"), language, V("emergencyContact"), null);
        Patient? patient = null;
        try
        {
            // The same checks as the card form; the number is taken only on commit.
            patient = new Patient(tenantId, 1, details, today, now);
        }
        catch (DomainValidationException ex)
        {
            result.AddIssue(ex.Field ?? "row", ex.Code);
        }

        if (result.Issues.Count > 0 || patient is null)
        {
            result.Status = ImportRowResult.Error;
            return result;
        }

        var plan = new PatientPlan(
            details, NameSearch.Key(patient.FirstName), NameSearch.Key(patient.LastName), patient.PhoneDigits);
        result.Plan = plan;
        result.Fingerprint = ImportCells.Fingerprint(
            $"patients|{plan.LastKey}|{plan.FirstKey}|{NameSearch.Key(patient.MiddleName)}|{patient.DateOfBirth:yyyy-MM-dd}|{patient.PhoneDigits}");
        return result;
    }

    private sealed record PatientPlan(PatientDetails Details, string FirstKey, string LastKey, string? PhoneDigits);

    private sealed record Candidate(Guid Id, int PatientNumber, string Name, DateOnly? DateOfBirth, string SearchKey, string? PhoneDigits);
}
