using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Staff;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Staff;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Staff;

/// <summary>
/// Weekly shifts of a doctor and the exceptions to them (task 2.4). Shifts: Employees.Manage. Exceptions (vacation,
/// external busy…): Employees.Manage or the doctor themself (v2.1 §3.3). Read: Employees.Read.
/// </summary>
public sealed class DoctorScheduleService(IAppDbContext db, ITenantContext tenantContext)
{
    public async Task<DoctorScheduleResponse> GetScheduleAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        await LoadMembershipAsync(membershipId, cancellationToken).ConfigureAwait(false);
        return await ReadScheduleAsync(membershipId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DoctorScheduleResponse> SaveScheduleAsync(Guid membershipId, SaveDoctorScheduleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var membership = await LoadMembershipAsync(membershipId, cancellationToken).ConfigureAwait(false);
        await EnsureDoctorAsync(membership, cancellationToken).ConfigureAwait(false);

        var shifts = (request.Shifts ?? [])
            .Select(s => new DoctorShift(membership.TenantId, membershipId, s.BranchId, IsoDay.ToDayOfWeek(s.Day, "shifts"), s.Start, s.End))
            .ToList();

        // Every branch must be active and assigned to the doctor in the profile.
        var assigned = await db.Employees.Where(e => e.MembershipId == membershipId)
            .SelectMany(e => e.Branches.Select(b => b.BranchId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var branchIds = shifts.Select(s => s.BranchId).Distinct().ToList();
        var branches = await db.Branches.AsNoTracking()
            .Where(b => branchIds.Contains(b.Id) && !b.IsArchived)
            .ToDictionaryAsync(b => b.Id, cancellationToken).ConfigureAwait(false);
        if (branchIds.Exists(id => !branches.ContainsKey(id) || !assigned.Contains(id)))
        {
            throw new DomainValidationException("shifts", ValidationCodes.NotAssigned, "The doctor is not assigned to this branch.");
        }

        DoctorShift.ValidateWeek(shifts, id => branches[id].OpeningHours);

        db.DoctorShifts.RemoveRange(await db.DoctorShifts.Where(s => s.MembershipId == membershipId).ToListAsync(cancellationToken).ConfigureAwait(false));
        db.DoctorShifts.AddRange(shifts);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ReadScheduleAsync(membershipId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Exceptions overlapping the local dates [from, to] (inclusive), in the clinic's time zone.</summary>
    public async Task<IReadOnlyList<ScheduleExceptionResponse>> GetExceptionsAsync(Guid membershipId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        await LoadMembershipAsync(membershipId, cancellationToken).ConfigureAwait(false);
        if (to < from || to.DayNumber - from.DayNumber > 731)
        {
            throw new DomainValidationException("to", ValidationCodes.Invalid, "The range must be at most two years.");
        }

        var zone = await ClinicTimeZoneAsync(cancellationToken).ConfigureAwait(false);
        var fromUtc = ToUtc(from.ToDateTime(TimeOnly.MinValue), zone, "from");
        var toUtc = ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), zone, "to");
        var items = await db.DoctorScheduleExceptions.AsNoTracking()
            .Where(e => e.MembershipId == membershipId && e.StartAtUtc < toUtc && e.EndAtUtc > fromUtc)
            .OrderBy(e => e.StartAtUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. items.Select(e => ToResponse(e, zone))];
    }

    public async Task<ScheduleExceptionResponse> CreateExceptionAsync(Guid membershipId, CreateScheduleExceptionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var membership = await LoadMembershipAsync(membershipId, cancellationToken).ConfigureAwait(false);
        EnsureCanEditTimeOff(membership);
        await EnsureDoctorAsync(membership, cancellationToken).ConfigureAwait(false);

        if (!Enum.TryParse<ScheduleExceptionKind>(request.Kind, ignoreCase: false, out var kind) || !Enum.IsDefined(kind) || int.TryParse(request.Kind, out _))
        {
            throw new DomainValidationException("kind", ValidationCodes.Invalid, "Unknown kind.");
        }

        var zone = await ClinicTimeZoneAsync(cancellationToken).ConfigureAwait(false);
        var item = new DoctorScheduleException(
            membership.TenantId, membershipId, kind, ToUtc(request.StartLocal, zone, "start"), ToUtc(request.EndLocal, zone, "end"), request.Note);

        var overlaps = await db.DoctorScheduleExceptions
            .AnyAsync(e => e.MembershipId == membershipId && e.StartAtUtc < item.EndAtUtc && e.EndAtUtc > item.StartAtUtc, cancellationToken)
            .ConfigureAwait(false);
        if (overlaps)
        {
            throw new DomainValidationException("start", ValidationCodes.Overlap, "The period overlaps another one of this doctor.");
        }

        db.DoctorScheduleExceptions.Add(item);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(item, zone);
    }

    public async Task DeleteExceptionAsync(Guid membershipId, Guid exceptionId, CancellationToken cancellationToken)
    {
        var membership = await LoadMembershipAsync(membershipId, cancellationToken).ConfigureAwait(false);
        EnsureCanEditTimeOff(membership);
        var item = await db.DoctorScheduleExceptions
            .SingleOrDefaultAsync(e => e.Id == exceptionId && e.MembershipId == membershipId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        db.DoctorScheduleExceptions.Remove(item);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<TenantMembership> LoadMembershipAsync(Guid membershipId, CancellationToken cancellationToken) =>
        await db.Memberships.Include(m => m.Roles)
            .SingleOrDefaultAsync(m => m.Id == membershipId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private async Task EnsureDoctorAsync(TenantMembership membership, CancellationToken cancellationToken)
    {
        var roleIds = membership.Roles.Select(r => r.RoleId).ToList();
        var isDoctor = await db.Roles.AnyAsync(r => roleIds.Contains(r.Id) && r.Code == RoleTemplates.Doctor, cancellationToken).ConfigureAwait(false);
        if (!isDoctor)
        {
            throw new DomainValidationException("membershipId", ValidationCodes.NotDoctor, "Only doctors have a schedule.");
        }
    }

    private void EnsureCanEditTimeOff(TenantMembership membership)
    {
        if (!tenantContext.HasPermission(Permissions.EmployeesManage) && membership.UserId != tenantContext.UserId)
        {
            throw new ForbiddenException("Only staff managers or the doctor themself can change exceptions.");
        }
    }

    private async Task<DoctorScheduleResponse> ReadScheduleAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        var shifts = await db.DoctorShifts.AsNoTracking().Where(s => s.MembershipId == membershipId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new DoctorScheduleResponse([.. shifts
            .OrderBy(s => IsoDay.From(s.Day)).ThenBy(s => s.Start)
            .Select(s => new DoctorShiftDto(s.BranchId, IsoDay.From(s.Day), s.Start, s.End))]);
    }

    private async Task<TimeZoneInfo> ClinicTimeZoneAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");
        var id = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.TimeZoneId).SingleAsync(cancellationToken).ConfigureAwait(false);
        return TimeZoneInfo.FindSystemTimeZoneById(id);
    }

    /// <summary>Wall-clock time in the clinic's zone to UTC. A time skipped by a DST change does not exist and is rejected.</summary>
    private static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo zone, string field)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(unspecified))
        {
            throw new DomainValidationException(field, ValidationCodes.Invalid, "This local time does not exist (clock change).");
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(unspecified, zone), TimeSpan.Zero);
    }

    private static ScheduleExceptionResponse ToResponse(DoctorScheduleException e, TimeZoneInfo zone) => new(
        e.Id,
        e.Kind.ToString(),
        e.StartAtUtc,
        e.EndAtUtc,
        TimeZoneInfo.ConvertTime(e.StartAtUtc, zone).DateTime,
        TimeZoneInfo.ConvertTime(e.EndAtUtc, zone).DateTime,
        zone.Id,
        e.Note);
}
