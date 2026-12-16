using DentaClinicHub.Application.Common;
using DentaClinicHub.Application.Scheduling;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.DataImport;
using DentaClinicHub.Domain.Patients;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.DataImport;

/// <summary>
/// Future appointments (task 3.11, ADR 0021). A row names the patient (card number, else a phone that only one card has),
/// the doctor (name or email), the branch and chair (may be left out when there is only one), the local date and time
/// and a duration or a service. The preview asks the Booking Engine (<see cref="BookingService.CheckAsync"/>) about
/// every row, so a busy doctor, a closed day or a time outside the shift shows next to the row; rows of the same file
/// that overlap each other are caught here. The commit books each row through <see cref="BookingService.CreateAsync"/>.
/// </summary>
internal sealed class AppointmentImportHandler(IAppDbContext db, BookingService booking, DateTimeOffset now)
{
    /// <param name="forCommit">Skip the Booking Engine check: the booking itself runs it under the locks.</param>
    public async Task<IReadOnlyList<ImportRowResult>> EvaluateAsync(
        IReadOnlyList<ImportRow> rows, IReadOnlyDictionary<string, int> mapping, bool forCommit, CancellationToken cancellationToken)
    {
        var context = await LoadContextAsync(rows, mapping, cancellationToken).ConfigureAwait(false);
        var results = rows.Select(r => Parse(r, mapping, context)).ToList();

        var fingerprints = results.Where(r => r.Fingerprint != null).Select(r => r.Fingerprint).Distinct().ToList();
        var imported = await PatientImportHandler.ImportedAsync(db, fingerprints, cancellationToken).ConfigureAwait(false);
        var earlier = new List<(ImportRowResult Row, AppointmentPlan Plan)>();
        var blocking = Appointment.BlockingStatuses;
        foreach (var result in results)
        {
            if (result.Plan is not AppointmentPlan plan)
            {
                continue;
            }

            var r = plan.Request;
            var end = plan.EndAtUtc;
            if (imported.Contains(result.Fingerprint!))
            {
                result.MarkDuplicate(ImportRowResult.AlreadyImported, null, null, null);
            }
            else if (earlier.FirstOrDefault(e => e.Row.Fingerprint == result.Fingerprint) is { Row: not null } same)
            {
                result.MarkDuplicate(ImportRowResult.Duplicate, null, null, same.Row.Row.RowNumber);
            }
            else if (earlier.FirstOrDefault(e => Overlaps(e.Plan, plan) && (e.Plan.Request.DoctorId == r.DoctorId || e.Plan.Request.ChairId == r.ChairId)) is { Row: not null } clash)
            {
                result.AddIssue("time", clash.Plan.Request.DoctorId == r.DoctorId ? SlotUnavailableReasons.DoctorBusy : SlotUnavailableReasons.ChairBusy);
                result.Status = ImportRowResult.Error;
                result.DuplicateOfRow = clash.Row.Row.RowNumber;
            }
            else if (!forCommit && await db.Appointments.AsNoTracking()
                         .Where(a => a.PatientId == r.PatientId && a.DoctorId == r.DoctorId && a.StartAtUtc == r.StartAtUtc
                                     && blocking.Contains(a.Status))
                         .Select(a => (Guid?)a.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) is { } existing)
            {
                // Already in the calendar (entered by hand, or by another import): not booked again.
                result.MarkDuplicate(ImportRowResult.Duplicate, existing, null, null);
            }
            else if (!forCommit)
            {
                await CheckAsync(result, r, cancellationToken).ConfigureAwait(false);
            }

            if (result.Status == ImportRowResult.Ok)
            {
                earlier.Add((result, plan));
            }
        }

        return results;
    }

    public async Task<Guid> BookAsync(ImportRowResult row, Guid batchId, CancellationToken cancellationToken)
    {
        // The key makes a repeated commit (after an interruption) replay the booking instead of booking twice.
        var key = $"import:{batchId:N}:{row.Row.RowNumber}";
        var appointment = await booking.CreateAsync(((AppointmentPlan)row.Plan!).Request, key, cancellationToken).ConfigureAwait(false);
        return appointment.Id;
    }

    private static bool Overlaps(AppointmentPlan a, AppointmentPlan b) =>
        a.Request.StartAtUtc < b.EndAtUtc && b.Request.StartAtUtc < a.EndAtUtc;

    private async Task CheckAsync(ImportRowResult result, CreateAppointmentRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await booking.CheckAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (SlotUnavailableException ex)
        {
            result.AddIssue("time", ex.Reason);
            result.Status = ImportRowResult.Error;
        }
        catch (DomainValidationException ex)
        {
            result.AddIssue(FieldOf(ex.Field), ex.Code);
            result.Status = ImportRowResult.Error;
        }
    }

    /// <summary>Booking Engine fields in the import's terms.</summary>
    internal static string FieldOf(string? bookingField) => bookingField switch
    {
        "startAtUtc" => "time",
        "doctorId" => "doctor",
        "chairId" => "chair",
        "branchId" => "branch",
        "patientId" => "patient",
        "serviceIds" => "service",
        null => "row",
        _ => bookingField,
    };

    private ImportRowResult Parse(ImportRow row, IReadOnlyDictionary<string, int> mapping, LookupContext context)
    {
        var values = ImportCells.Values(row, ImportFields.Appointments, mapping);
        var result = new ImportRowResult(row, values);
        string? V(string key) => ImportCells.Value(values, key);

        if (!ImportValues.TryDate(V("date"), out var date) || (date is null && V("date") is null))
        {
            result.AddIssue("date", date is null && V("date") is null ? ValidationCodes.Required : ValidationCodes.Invalid);
        }

        if (!ImportValues.TryTime(V("time"), out var time) || time is null)
        {
            result.AddIssue("time", V("time") is null ? ValidationCodes.Required : ValidationCodes.Invalid);
        }

        if (!ImportValues.TryWholeNumber(V("durationMinutes"), out var duration))
        {
            result.AddIssue("durationMinutes", ValidationCodes.Invalid);
        }

        var branch = Match(result, "branch", V("branch"), context.Branches, b => [b.Name]);
        var doctor = Match(result, "doctor", V("doctor"), context.Doctors, d => [d.Name, d.Email], allowSingle: false);
        var chair = branch is null ? null : Match(result, "chair", V("chair"), context.Chairs.Where(c => c.BranchId == branch.Id).ToList(), c => [c.Name]);
        var patientId = MatchPatient(result, V("patientNumber"), V("phone"), context);
        Guid? serviceId = null;
        if (V("service") is { } serviceName)
        {
            serviceId = context.Services.TryGetValue(serviceName.Trim(), out var id) ? id : null;
            if (serviceId is null)
            {
                result.AddIssue("service", ValidationCodes.NotFound);
            }
        }

        if (duration is null && serviceId is null && result.Issues.All(i => i.Field != "durationMinutes"))
        {
            result.AddIssue("durationMinutes", ValidationCodes.Required);
        }

        if (result.Issues.Count > 0 || branch is null || doctor is null || chair is null || patientId is null || date is null || time is null)
        {
            result.Status = ImportRowResult.Error;
            return result;
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(branch.TimeZoneId);
        var startUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.Value.ToDateTime(time.Value), zone), TimeSpan.Zero);
        if (startUtc < now)
        {
            result.AddIssue("time", ValidationCodes.InPast);
            result.Status = ImportRowResult.Error;
            return result;
        }

        var request = new CreateAppointmentRequest(
            branch.Id, patientId.Value, doctor.Id, chair.Id, startUtc, serviceId is { } s ? [s] : null, duration, null, V("reason"), null);
        var minutes = duration ?? context.ServiceMinutes.GetValueOrDefault(serviceId!.Value, 0);
        result.Plan = new AppointmentPlan(request, startUtc.AddMinutes(minutes));
        result.Fingerprint = ImportCells.Fingerprint($"appointments|{patientId:N}|{doctor.Id:N}|{startUtc:O}");
        return result;
    }

    /// <summary>The one record whose name matches; when the cell is empty, the only record there is (one branch, one chair).</summary>
    private static T? Match<T>(ImportRowResult result, string field, string? text, IReadOnlyList<T> items, Func<T, string?[]> names, bool allowSingle = true)
        where T : class
    {
        if (text is null)
        {
            if (allowSingle && items.Count == 1)
            {
                return items[0];
            }

            result.AddIssue(field, ValidationCodes.Required);
            return null;
        }

        var key = ImportFields.Normalize(text);
        var nameKey = NameSearch.Key(text);
        var found = items.Where(i => names(i).Any(n => n is not null
            && (ImportFields.Normalize(n) == key || (nameKey.Length > 0 && NameSearch.Key(n) == nameKey)))).ToList();
        if (found.Count == 1)
        {
            return found[0];
        }

        result.AddIssue(field, found.Count == 0 ? ValidationCodes.NotFound : ValidationCodes.Ambiguous);
        return null;
    }

    private static Guid? MatchPatient(ImportRowResult result, string? numberText, string? phone, LookupContext context)
    {
        if (numberText is not null)
        {
            if (ImportValues.TryWholeNumber(numberText.TrimStart('№', '#'), out var number) && number is { } n && context.ByNumber.TryGetValue(n, out var id))
            {
                return id;
            }

            result.AddIssue("patientNumber", ValidationCodes.NotFound);
            return null;
        }

        if (phone is null)
        {
            result.AddIssue("patientNumber", ValidationCodes.Required);
            return null;
        }

        var digits = PhoneDigits(phone);
        var matches = digits is null ? [] : context.ByPhone.Where(p => p.Digits == digits).Select(p => p.Id).Distinct().ToList();
        if (matches.Count == 1)
        {
            return matches[0];
        }

        result.AddIssue("phone", matches.Count == 0 ? ValidationCodes.NotFound : ValidationCodes.Ambiguous);
        return null;
    }

    private static string? PhoneDigits(string? phone)
    {
        try
        {
            return Patient.NormalizePhone("phone", phone) is { } e164 ? NameSearch.Digits(e164) : null;
        }
        catch (DomainValidationException)
        {
            return null;
        }
    }

    private async Task<LookupContext> LoadContextAsync(IReadOnlyList<ImportRow> rows, IReadOnlyDictionary<string, int> mapping, CancellationToken ct)
    {
        var values = rows.Select(r => ImportCells.Values(r, ImportFields.Appointments, mapping)).ToList();
        var numbers = values.Select(v => ImportCells.Value(v, "patientNumber"))
            .Select(t => t is not null && ImportValues.TryWholeNumber(t.TrimStart('№', '#'), out var n) ? n : null)
            .Where(n => n is not null).Select(n => n!.Value).Distinct().ToList();
        var phones = values.Select(v => PhoneDigits(ImportCells.Value(v, "phone"))).Where(d => d is not null).Distinct().ToList();

        var byNumber = numbers.Count == 0
            ? []
            : await db.Patients.AsNoTracking().Where(p => numbers.Contains(p.PatientNumber) && !p.IsArchived)
                .ToDictionaryAsync(p => p.PatientNumber, p => p.Id, ct).ConfigureAwait(false);
        var byPhone = phones.Count == 0
            ? []
            : await db.Patients.AsNoTracking().Where(p => phones.Contains(p.PhoneDigits) && !p.IsArchived)
                .Select(p => new PhoneMatch(p.Id, p.PhoneDigits!)).ToListAsync(ct).ConfigureAwait(false);

        var branches = await db.Branches.AsNoTracking().Where(b => !b.IsArchived)
            .Select(b => new BranchRef(b.Id, b.Name, b.TimeZoneId)).ToListAsync(ct).ConfigureAwait(false);
        var chairs = await db.DentalChairs.AsNoTracking().Where(c => !c.IsArchived)
            .Select(c => new ChairRef(c.Id, c.BranchId, c.Name)).ToListAsync(ct).ConfigureAwait(false);

        // Active members with the Doctor role (the Booking Engine checks the branch).
        var doctors = await (from m in db.Memberships.AsNoTracking()
                             join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                             where m.Status == MembershipStatus.Active
                                   && m.Roles.Any(ur => db.Roles.Any(r => r.Id == ur.RoleId && r.Code == RoleTemplates.Doctor))
                             select new DoctorRef(m.Id, u.DisplayName, u.Email))
            .ToListAsync(ct).ConfigureAwait(false);

        var services = await db.Services.AsNoTracking().Where(s => !s.IsArchived)
            .Select(s => new { s.Id, s.Name, s.DurationMinutes }).ToListAsync(ct).ConfigureAwait(false);
        return new LookupContext(
            byNumber,
            byPhone,
            branches,
            chairs,
            doctors,
            services.GroupBy(s => s.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase),
            services.ToDictionary(s => s.Id, s => s.DurationMinutes));
    }

    private sealed record AppointmentPlan(CreateAppointmentRequest Request, DateTimeOffset EndAtUtc);

    private sealed record BranchRef(Guid Id, string Name, string TimeZoneId);

    private sealed record ChairRef(Guid Id, Guid BranchId, string Name);

    private sealed record DoctorRef(Guid Id, string Name, string Email);

    private sealed record PhoneMatch(Guid Id, string Digits);

    private sealed record LookupContext(
        Dictionary<int, Guid> ByNumber,
        List<PhoneMatch> ByPhone,
        List<BranchRef> Branches,
        List<ChairRef> Chairs,
        List<DoctorRef> Doctors,
        Dictionary<string, Guid> Services,
        Dictionary<Guid, int> ServiceMinutes);
}
