using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Platform;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Scheduling;

/// <summary>
/// The single entry point that puts a visit in the calendar (spec 13, v2.1 §3.1). Reception uses it now; Marketplace
/// confirmation, rescheduling and import will use the same checks. Inside one transaction it locks the doctor and the
/// chair, re-reads everything it decides on and either saves the visit or answers 409 SLOT_UNAVAILABLE.
/// </summary>
public sealed class BookingService(IAppDbContext db, ITenantContext tenantContext, IResourceLocks locks, TimeProvider clock)
{
    public static readonly TimeSpan IdempotencyLifetime = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly BookingSource[] ClinicSources = [BookingSource.Reception, BookingSource.Phone, BookingSource.WalkIn];

    public async Task<AppointmentResponse> CreateAsync(CreateAppointmentRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");
        var source = ParseSource(request.Source);
        var serviceIds = request.ServiceIds ?? [];
        if (serviceIds.Distinct().Count() != serviceIds.Count)
        {
            throw new DomainValidationException("serviceIds", ValidationCodes.Duplicate, "A service is listed twice.");
        }

        var key = NormalizeKey(idempotencyKey);
        var hash = key is null ? null : Hash(request);

        return await locks.RunLockedAsync(
            [LockKeys.Doctor(tenantId, request.DoctorId), LockKeys.Chair(tenantId, request.ChairId)],
            async ct =>
            {
                if (key is not null && await ReplayAsync(key, hash!, ct).ConfigureAwait(false) is { } replay)
                {
                    return replay;
                }

                var now = clock.GetUtcNow();
                var appointment = await BuildAsync(tenantId, request, source, now, ct).ConfigureAwait(false);
                await EnsureAvailableAsync(appointment, ct).ConfigureAwait(false);

                db.Appointments.Add(appointment);
                db.AppointmentStatusHistory.Add(new AppointmentStatusChange(
                    tenantId, appointment.Id, null, appointment.Status, null, tenantContext.UserId, now));
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                var response = (await ToResponsesAsync([appointment], ct).ConfigureAwait(false))[0];
                if (key is not null)
                {
                    var record = new IdempotencyRecord(tenantId, key, hash!, now, IdempotencyLifetime);
                    record.Complete(201, JsonSerializer.Serialize(response, Json));
                    db.IdempotencyRecords.Add(record);
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                }

                return response;
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs every check of <see cref="CreateAsync"/> without booking (import preview, task 3.10/3.11): throws the same
    /// validation or slot errors. Nothing is locked, so the answer can change before the real booking.
    /// </summary>
    public async Task CheckAsync(CreateAppointmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");
        var appointment = await BuildAsync(tenantId, request, ParseSource(request.Source), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        await EnsureAvailableAsync(appointment, cancellationToken).ConfigureAwait(false);
    }

    public const int MaxSeriesCount = 12;
    public const int MaxSeriesIntervalWeeks = 52;

    /// <summary>
    /// Books a series (e.g. every 4 weeks) visit by visit through <see cref="CreateAsync"/>: each visit is locked and
    /// checked on its own, a date that does not fit is reported and skipped. Visit i of a retried request uses the key
    /// "{key}:{i}", so a repeat after a lost answer books nothing twice.
    /// </summary>
    public async Task<AppointmentSeriesResponse> CreateSeriesAsync(CreateAppointmentSeriesRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Count is < 2 or > MaxSeriesCount)
        {
            throw new DomainValidationException("count", ValidationCodes.Invalid, $"2–{MaxSeriesCount} visits.");
        }

        if (request.IntervalWeeks is < 1 or > MaxSeriesIntervalWeeks)
        {
            throw new DomainValidationException("intervalWeeks", ValidationCodes.Invalid, $"Every 1–{MaxSeriesIntervalWeeks} weeks.");
        }

        var key = NormalizeKey(idempotencyKey);
        if (key is not null && key.Length > IdempotencyRecord.KeyMaxLength - 3)
        {
            throw new DomainValidationException("Idempotency-Key", ValidationCodes.Invalid, $"At most {IdempotencyRecord.KeyMaxLength - 3} characters for a series.");
        }

        var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == request.BranchId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainValidationException("branchId", ValidationCodes.Invalid, "Unknown branch.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(branch.TimeZoneId);
        var firstLocal = BranchClock.ToLocal(request.FirstStartAtUtc.ToUniversalTime(), zone);

        var created = new List<AppointmentResponse>();
        var skipped = new List<SeriesSkippedDto>();
        for (var i = 0; i < request.Count; i++)
        {
            // Same clinic time each time, also across a clock change.
            var local = firstLocal.AddDays(7 * request.IntervalWeeks * i);
            var start = BranchClock.ToUtc(DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local), zone);
            var item = new CreateAppointmentRequest(
                request.BranchId, request.PatientId, request.DoctorId, request.ChairId, start, request.ServiceIds, request.DurationMinutes,
                request.Source, request.Reason, request.Notes);
            try
            {
                created.Add(await CreateAsync(item, key is null ? null : $"{key}:{i}", cancellationToken).ConfigureAwait(false));
            }
            catch (SlotUnavailableException e)
            {
                skipped.Add(new SeriesSkippedDto(start, e.Reason));
            }
            catch (DomainValidationException e) when (i > 0 || e.Code == ValidationCodes.InPast)
            {
                // A wrong request (unknown patient, service not provided…) fails on the first visit and answers 400.
                skipped.Add(new SeriesSkippedDto(start, e.Code ?? ValidationCodes.Invalid));
            }
        }

        return new AppointmentSeriesResponse(created, skipped);
    }

    public async Task<AppointmentResponse> GetAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var appointment = await db.Appointments.AsNoTracking().Include(a => a.Services)
            .SingleOrDefaultAsync(a => a.Id == appointmentId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        return (await ToResponsesAsync([appointment], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>Visits overlapping [fromUtc, toUtc), at most 31 days (366 for one patient), optionally of one branch, doctor, chair or patient.</summary>
    public async Task<IReadOnlyList<AppointmentResponse>> ListAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, Guid? branchId, Guid? doctorId, Guid? chairId, Guid? patientId, CancellationToken cancellationToken)
    {
        // A patient's visits may be read for a year at once; a calendar view for at most a month.
        var maxRange = TimeSpan.FromDays(patientId is null ? 31 : 366);
        if (toUtc <= fromUtc || toUtc - fromUtc > maxRange)
        {
            throw new DomainValidationException("to", ValidationCodes.Invalid, "The range must be positive and at most 31 days (366 for one patient).");
        }

        var query = db.Appointments.AsNoTracking().Include(a => a.Services)
            .Where(a => a.StartAtUtc < toUtc && a.EndAtUtc > fromUtc);
        if (branchId is { } b)
        {
            query = query.Where(a => a.BranchId == b);
        }

        if (doctorId is { } d)
        {
            query = query.Where(a => a.DoctorId == d);
        }

        if (chairId is { } c)
        {
            query = query.Where(a => a.ChairId == c);
        }

        if (patientId is { } p)
        {
            query = query.Where(a => a.PatientId == p);
        }

        var items = await query.OrderBy(a => a.StartAtUtc).ThenBy(a => a.Id).Take(2000).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ToResponsesAsync(items, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Moves a Scheduled or Confirmed visit (new time, doctor or chair in the same branch) atomically: the old and the
    /// new doctor and chair are locked, the new slot is checked like a new booking (ignoring the visit itself), and on
    /// any error the visit stays where it was.
    /// </summary>
    public async Task<AppointmentResponse> RescheduleAsync(Guid appointmentId, RescheduleAppointmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");
        var current = await db.Appointments.AsNoTracking().Where(a => a.Id == appointmentId)
            .Select(a => new { a.DoctorId, a.ChairId }).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        var doctorId = request.DoctorId ?? current.DoctorId;
        var chairId = request.ChairId ?? current.ChairId;
        string[] keys =
        [
            LockKeys.Doctor(tenantId, current.DoctorId), LockKeys.Chair(tenantId, current.ChairId),
            LockKeys.Doctor(tenantId, doctorId), LockKeys.Chair(tenantId, chairId),
        ];

        return await locks.RunLockedAsync(keys, async ct =>
        {
            var appointment = await db.Appointments.Include(a => a.Services).SingleAsync(a => a.Id == appointmentId, ct).ConfigureAwait(false);
            if (appointment.DoctorId != current.DoctorId || appointment.ChairId != current.ChairId)
            {
                // Moved by someone else between the read and the locks: our locks may not cover it.
                throw new SlotUnavailableException(SlotUnavailableReasons.Busy);
            }

            if (!appointment.CanBeMoved)
            {
                throw new DomainValidationException("status", ValidationCodes.InvalidTransition, $"A {appointment.Status} visit cannot be moved.");
            }

            if (doctorId != appointment.DoctorId)
            {
                await EnsureDoctorAsync(doctorId, appointment.BranchId, ct).ConfigureAwait(false);
                await ServiceDurationsAsync([.. appointment.Services.Select(s => s.ServiceId)], doctorId, ct).ConfigureAwait(false);
            }

            if (chairId != appointment.ChairId)
            {
                await LoadChairAsync(appointment.BranchId, chairId, ct).ConfigureAwait(false);
            }

            var start = request.StartAtUtc.ToUniversalTime();
            var end = request.DurationMinutes is { } minutes ? start.AddMinutes(minutes) : start + (appointment.EndAtUtc - appointment.StartAtUtc);
            Appointment.Validate(start, end);
            if (start < clock.GetUtcNow())
            {
                throw new DomainValidationException("startAtUtc", ValidationCodes.InPast, "The time is already in the past.");
            }

            appointment.MoveTo(new AppointmentSlot(appointment.BranchId, doctorId, chairId, start, end));
            await EnsureAvailableAsync(appointment, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return (await ToResponsesAsync([appointment], ct).ConfigureAwait(false))[0];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A status change of the state machine (spec 09). Every allowed change starts from a status that already holds the
    /// time, so no lock is needed; a parallel change of the same visit fails on its row version (409).
    /// </summary>
    public async Task<AppointmentResponse> ChangeStatusAsync(Guid appointmentId, AppointmentStatus to, string? reason, CancellationToken cancellationToken)
    {
        var appointment = await db.Appointments.Include(a => a.Services).SingleOrDefaultAsync(a => a.Id == appointmentId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        var now = clock.GetUtcNow();
        db.AppointmentStatusHistory.Add(appointment.ChangeStatus(to, reason, tenantContext.UserId, now));
        if (to == AppointmentStatus.Completed && appointment.PatientId is { } patientId)
        {
            // In the same transaction: the Worker updates the patient's recall items (task 3.9, ADR 0019). Ids only.
            db.OutboxMessages.Add(new OutboxMessage(
                appointment.TenantId,
                AppointmentCompletedEvent.Type,
                JsonSerializer.Serialize(new AppointmentCompletedEvent(appointment.Id, patientId), Json),
                now));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToResponsesAsync([appointment], cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<IReadOnlyList<AppointmentStatusChangeDto>> GetHistoryAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        if (!await db.Appointments.AnyAsync(a => a.Id == appointmentId, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }

        var rows = await (from h in db.AppointmentStatusHistory.AsNoTracking()
                          where h.AppointmentId == appointmentId
                          orderby h.ChangedAtUtc, h.Id
                          select h).ToListAsync(cancellationToken).ConfigureAwait(false);
        var userIds = rows.Where(r => r.ChangedByUserId != null).Select(r => r.ChangedByUserId!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new AppointmentStatusChangeDto(
            r.FromStatus?.ToString(), r.ToStatus.ToString(), r.Reason, r.ChangedByUserId is { } u && names.TryGetValue(u, out var n) ? n : null, r.ChangedAtUtc))];
    }

    /// <summary>Choices for the booking form of a branch. The server still checks everything on create.</summary>
    public async Task<BookingOptionsResponse> GetOptionsAsync(Guid branchId, CancellationToken cancellationToken)
    {
        if (!await db.Branches.AnyAsync(b => b.Id == branchId && !b.IsArchived, cancellationToken).ConfigureAwait(false))
        {
            throw new NotFoundException();
        }

        var doctors = (await BranchResources.DoctorsAsync(db, branchId, cancellationToken).ConfigureAwait(false))
            .Select(d => new BookingDoctorDto(d.DoctorId, d.Name)).ToList();
        var chairs = await BranchResources.ChairsAsync(db, branchId, cancellationToken).ConfigureAwait(false);
        var services = await db.Services.AsNoTracking().Include(s => s.Doctors).Where(s => !s.IsArchived).OrderBy(s => s.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new BookingOptionsResponse(
            doctors,
            chairs,
            [.. services.Select(s => new BookingServiceDto(s.Id, s.Name, s.DurationMinutes, [.. s.Doctors.Select(d => d.MembershipId)]))]);
    }

    // ---- Inside the transaction ----

    private async Task<AppointmentResponse?> ReplayAsync(string key, string hash, CancellationToken cancellationToken)
    {
        var existing = await db.IdempotencyRecords.SingleOrDefaultAsync(r => r.Key == key, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return null;
        }

        if (existing.ExpiresAtUtc <= clock.GetUtcNow())
        {
            db.IdempotencyRecords.Remove(existing);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        if (existing.RequestHash != hash || existing.ResponseBody is null)
        {
            throw new DomainValidationException("Idempotency-Key", ValidationCodes.IdempotencyKeyReused, "This key was used for another request.");
        }

        return JsonSerializer.Deserialize<AppointmentResponse>(existing.ResponseBody, Json);
    }

    /// <summary>Checks the request against current data (400 for wrong input) and builds the visit.</summary>
    private async Task<Appointment> BuildAsync(Guid tenantId, CreateAppointmentRequest request, BookingSource source, DateTimeOffset now, CancellationToken ct)
    {
        var branch = await db.Branches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == request.BranchId, ct).ConfigureAwait(false);
        if (branch is null || branch.IsArchived)
        {
            throw new DomainValidationException("branchId", branch is null ? ValidationCodes.Invalid : ValidationCodes.Archived, "Unknown or archived branch.");
        }

        var chair = await LoadChairAsync(branch.Id, request.ChairId, ct).ConfigureAwait(false);

        var patient = await db.Patients.AsNoTracking().SingleOrDefaultAsync(p => p.Id == request.PatientId, ct).ConfigureAwait(false);
        if (patient is null || patient.IsArchived)
        {
            throw new DomainValidationException("patientId", patient is null ? ValidationCodes.Invalid : ValidationCodes.Archived, "Unknown or archived patient.");
        }

        await EnsureDoctorAsync(request.DoctorId, branch.Id, ct).ConfigureAwait(false);

        var durations = await ServiceDurationsAsync(request.ServiceIds ?? [], request.DoctorId, ct).ConfigureAwait(false);
        var minutes = request.DurationMinutes ?? (durations.Count > 0 ? durations.Sum(d => d.Minutes) : (int?)null)
            ?? throw new DomainValidationException("durationMinutes", ValidationCodes.Required, "Choose a service or enter the duration.");
        var start = request.StartAtUtc.ToUniversalTime();
        var end = start.AddMinutes(minutes);
        Appointment.Validate(start, end);
        if (start < now)
        {
            throw new DomainValidationException("startAtUtc", ValidationCodes.InPast, "The time is already in the past.");
        }

        var appointment = new Appointment(
            tenantId, new AppointmentSlot(branch.Id, request.DoctorId, chair.Id, start, end), patient.Id, source, request.Reason, request.Notes, tenantContext.UserId, now);
        foreach (var (id, duration) in durations)
        {
            appointment.AddService(id, duration);
        }

        return appointment;
    }

    private async Task<Domain.Clinics.DentalChair> LoadChairAsync(Guid branchId, Guid chairId, CancellationToken ct)
    {
        var chair = await db.DentalChairs.AsNoTracking().SingleOrDefaultAsync(c => c.Id == chairId && c.BranchId == branchId, ct).ConfigureAwait(false);
        return chair is null || chair.IsArchived
            ? throw new DomainValidationException("chairId", chair is null ? ValidationCodes.Invalid : ValidationCodes.Archived, "Unknown chair of this branch, or archived.")
            : chair;
    }

    /// <summary>Each service with this doctor's duration (or the service's); a service with a list of doctors is only theirs.</summary>
    private async Task<List<(Guid Id, int Minutes)>> ServiceDurationsAsync(IReadOnlyCollection<Guid> serviceIds, Guid doctorId, CancellationToken ct)
    {
        var services = await db.Services.AsNoTracking().Include(s => s.Doctors)
            .Where(s => serviceIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct).ConfigureAwait(false);
        var durations = new List<(Guid Id, int Minutes)>();
        foreach (var id in serviceIds)
        {
            if (!services.TryGetValue(id, out var service) || service.IsArchived)
            {
                throw new DomainValidationException("serviceIds", ValidationCodes.Invalid, "Unknown or archived service.");
            }

            var doctors = service.Doctors;
            var byDoctor = doctors.FirstOrDefault(d => d.MembershipId == doctorId);
            if (doctors.Count > 0 && byDoctor is null)
            {
                throw new DomainValidationException("serviceIds", ValidationCodes.NotProvided, "The doctor does not provide this service.");
            }

            durations.Add((id, byDoctor?.DurationMinutes ?? service.DurationMinutes));
        }

        return durations;
    }

    /// <summary>An active doctor of this clinic who works in the branch (profile, task 2.3).</summary>
    private async Task EnsureDoctorAsync(Guid membershipId, Guid branchId, CancellationToken ct)
    {
        var membership = await db.Memberships.AsNoTracking().Include(m => m.Roles)
            .SingleOrDefaultAsync(m => m.Id == membershipId, ct).ConfigureAwait(false);
        if (membership is null || !membership.IsActive)
        {
            throw new DomainValidationException("doctorId", ValidationCodes.Invalid, "Unknown or inactive staff member.");
        }

        var roleIds = membership.Roles.Select(r => r.RoleId).ToList();
        if (!await db.Roles.AnyAsync(r => roleIds.Contains(r.Id) && r.Code == RoleTemplates.Doctor, ct).ConfigureAwait(false))
        {
            throw new DomainValidationException("doctorId", ValidationCodes.NotDoctor, "Only doctors take appointments.");
        }

        var assigned = await db.Employees.Where(e => e.MembershipId == membershipId)
            .AnyAsync(e => e.Branches.Any(b => b.BranchId == branchId), ct).ConfigureAwait(false);
        if (!assigned)
        {
            throw new DomainValidationException("doctorId", ValidationCodes.NotAssigned, "The doctor does not work in this branch.");
        }
    }

    /// <summary>The time rules and the overlap invariant of spec 09; runs while the doctor and chair are locked.</summary>
    private async Task EnsureAvailableAsync(Appointment a, CancellationToken ct)
    {
        var branch = await db.Branches.AsNoTracking().SingleAsync(b => b.Id == a.BranchId, ct).ConfigureAwait(false);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(branch.TimeZoneId);
        var localStart = TimeZoneInfo.ConvertTime(a.StartAtUtc, zone).DateTime;
        var localEnd = TimeZoneInfo.ConvertTime(a.EndAtUtc, zone).DateTime;
        var date = DateOnly.FromDateTime(localStart);

        var closed = await db.ClosureDays.AnyAsync(c => c.Date == date && (c.BranchId == null || c.BranchId == a.BranchId), ct).ConfigureAwait(false);
        var shifts = await db.DoctorShifts.AsNoTracking()
            .Where(s => s.MembershipId == a.DoctorId && s.BranchId == a.BranchId)
            .Select(s => new { s.Day, s.Start, s.End })
            .ToListAsync(ct).ConfigureAwait(false);
        var reason = WorkingTime.Check(localStart, localEnd, closed, branch.OpeningHours, shifts.Select(s => (s.Day, s.Start, s.End)));
        if (reason is not null)
        {
            throw new SlotUnavailableException(reason);
        }

        if (await db.DoctorScheduleExceptions.AnyAsync(e => e.MembershipId == a.DoctorId && e.StartAtUtc < a.EndAtUtc && e.EndAtUtc > a.StartAtUtc, ct).ConfigureAwait(false))
        {
            throw new SlotUnavailableException(SlotUnavailableReasons.DoctorAbsent);
        }

        var blocking = Appointment.BlockingStatuses;
        var overlapping = db.Appointments.Where(o => o.Id != a.Id && blocking.Contains(o.Status) && o.StartAtUtc < a.EndAtUtc && o.EndAtUtc > a.StartAtUtc);
        if (await overlapping.AnyAsync(o => o.DoctorId == a.DoctorId, ct).ConfigureAwait(false))
        {
            throw new SlotUnavailableException(SlotUnavailableReasons.DoctorBusy);
        }

        if (await overlapping.AnyAsync(o => o.ChairId == a.ChairId, ct).ConfigureAwait(false))
        {
            throw new SlotUnavailableException(SlotUnavailableReasons.ChairBusy);
        }
    }

    // ---- Helpers ----

    private static BookingSource ParseSource(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return BookingSource.Reception;
        }

        return !int.TryParse(value, out _) && Enum.TryParse<BookingSource>(value, ignoreCase: false, out var parsed) && ClinicSources.Contains(parsed)
            ? parsed
            : throw new DomainValidationException("source", ValidationCodes.Invalid, "Reception, Phone or WalkIn.");
    }

    private static string? NormalizeKey(string? key)
    {
        if (key is null)
        {
            return null;
        }

        var trimmed = key.Trim();
        return trimmed.Length is > 0 and <= IdempotencyRecord.KeyMaxLength
            ? trimmed
            : throw new DomainValidationException("Idempotency-Key", ValidationCodes.Invalid, $"1–{IdempotencyRecord.KeyMaxLength} characters.");
    }

    private static string Hash(CreateAppointmentRequest request)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("POST appointments\n" + JsonSerializer.Serialize(request, Json)));
        return Convert.ToHexStringLower(bytes);
    }

    private async Task<IReadOnlyList<AppointmentResponse>> ToResponsesAsync(IReadOnlyList<Appointment> items, CancellationToken ct)
    {
        var branchIds = items.Select(a => a.BranchId).Distinct().ToList();
        var chairIds = items.Select(a => a.ChairId).Distinct().ToList();
        var patientIds = items.Where(a => a.PatientId is not null).Select(a => a.PatientId!.Value).Distinct().ToList();
        var doctorIds = items.Select(a => a.DoctorId).Distinct().ToList();
        var serviceIds = items.SelectMany(a => a.Services.Select(s => s.ServiceId)).Distinct().ToList();

        var branches = await db.Branches.AsNoTracking().Where(b => branchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct).ConfigureAwait(false);
        var chairs = await db.DentalChairs.AsNoTracking().Where(c => chairIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct).ConfigureAwait(false);
        var patients = await db.Patients.AsNoTracking().Where(p => patientIds.Contains(p.Id))
            .Select(p => new { p.Id, p.PatientNumber, Name = p.LastName + " " + p.FirstName })
            .ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);
        var doctors = await (from m in db.Memberships.AsNoTracking()
                             join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                             where doctorIds.Contains(m.Id)
                             select new { m.Id, u.DisplayName }).ToDictionaryAsync(d => d.Id, d => d.DisplayName, ct).ConfigureAwait(false);
        var services = await db.Services.AsNoTracking().Where(s => serviceIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct).ConfigureAwait(false);
        var appointmentIds = items.Select(a => a.Id).ToList();
        var encounters = await db.Encounters.AsNoTracking().Where(e => appointmentIds.Contains(e.AppointmentId))
            .ToDictionaryAsync(e => e.AppointmentId, e => e.Id, ct).ConfigureAwait(false);
        var now = clock.GetUtcNow();

        return [.. items.Select(a =>
        {
            var patient = a.PatientId is { } pid && patients.TryGetValue(pid, out var p) ? p : null;
            return new AppointmentResponse(
                a.Id,
                a.BranchId,
                branches.GetValueOrDefault(a.BranchId, string.Empty),
                a.PatientId,
                patient?.PatientNumber,
                patient?.Name,
                a.DoctorId,
                doctors.GetValueOrDefault(a.DoctorId, string.Empty),
                a.ChairId,
                chairs.GetValueOrDefault(a.ChairId, string.Empty),
                a.StartAtUtc,
                a.EndAtUtc,
                a.Status.ToString(),
                a.Source.ToString(),
                a.Reason,
                a.Notes,
                [.. a.Services.OrderBy(s => s.SortOrder).Select(s => new AppointmentServiceDto(s.ServiceId, services.GetValueOrDefault(s.ServiceId, string.Empty), s.DurationMinutes))],
                a.CreatedAtUtc,
                a.CancelReason,
                a.AllowedActions(now),
                encounters.TryGetValue(a.Id, out var encounterId) ? encounterId : null);
        })];
    }
}
