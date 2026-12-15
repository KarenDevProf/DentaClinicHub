using DentClinicHub.Application.Common;
using DentClinicHub.Contracts.Clinics;
using DentClinicHub.Domain;
using DentClinicHub.Domain.Clinics;
using DentClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentClinicHub.Application.Clinics;

/// <summary>Clinic details, branches with opening hours and non-working days (task 2.1). Tenant filters scope every query.</summary>
public sealed class ClinicService(IAppDbContext db, ITenantContext tenantContext, TimeProvider clock)
{
    public async Task<ClinicResponse> GetClinicAsync(CancellationToken cancellationToken) =>
        ToResponse(await LoadTenantAsync(cancellationToken).ConfigureAwait(false));

    public async Task<ClinicResponse> UpdateClinicAsync(UpdateClinicRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenant = await LoadTenantAsync(cancellationToken).ConfigureAwait(false);
        tenant.UpdateDetails(new ClinicDetails(
            request.Name, request.LegalName, request.TaxNumber, request.RegistrationNumber, request.Phone,
            request.Email, request.Website, request.Address, request.City, request.DefaultLocale));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(tenant);
    }

    public async Task<IReadOnlyList<BranchResponse>> GetBranchesAsync(CancellationToken cancellationToken)
    {
        var branches = await db.Branches.AsNoTracking()
            .OrderBy(b => b.IsArchived).ThenBy(b => b.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. branches.Select(ToResponse)];
    }

    public async Task<BranchResponse> GetBranchAsync(Guid branchId, CancellationToken cancellationToken) =>
        ToResponse(await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false));

    public async Task<BranchResponse> CreateBranchAsync(SaveBranchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var branch = new Branch(RequireTenant(), ToDetails(request), ToIntervals(request.OpeningHours), clock.GetUtcNow());
        db.Branches.Add(branch);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(branch);
    }

    public async Task<BranchResponse> UpdateBranchAsync(Guid branchId, SaveBranchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var branch = await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false);
        branch.Update(ToDetails(request), ToIntervals(request.OpeningHours));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(branch);
    }

    /// <summary>Hides a branch from new work. The last active branch cannot be archived: a clinic always has one.</summary>
    public async Task<BranchResponse> ArchiveBranchAsync(Guid branchId, CancellationToken cancellationToken)
    {
        var branch = await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false);
        if (!branch.IsArchived)
        {
            var othersActive = await db.Branches.AnyAsync(b => b.Id != branchId && !b.IsArchived, cancellationToken).ConfigureAwait(false);
            if (!othersActive)
            {
                throw new DomainValidationException("branch", ValidationCodes.LastActiveBranch, "The last active branch cannot be archived.");
            }

            branch.Archive();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return ToResponse(branch);
    }

    public async Task<BranchResponse> RestoreBranchAsync(Guid branchId, CancellationToken cancellationToken)
    {
        var branch = await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false);
        branch.Restore();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(branch);
    }

    /// <summary>Non-working days in [from, to] (inclusive dates), ordered by date.</summary>
    public async Task<IReadOnlyList<ClosureDayResponse>> GetClosureDaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to < from || to.DayNumber - from.DayNumber > 731)
        {
            throw new DomainValidationException("to", ValidationCodes.Invalid, "The period must be from <= to and at most two years.");
        }

        return await db.ClosureDays.AsNoTracking()
            .Where(c => c.Date >= from && c.Date <= to)
            .OrderBy(c => c.Date).ThenBy(c => c.Name)
            .Select(c => new ClosureDayResponse(c.Id, c.BranchId, c.Date, c.Name))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ClosureDayResponse> CreateClosureDayAsync(CreateClosureDayRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.BranchId is { } branchId)
        {
            // 404 for a branch of another clinic, before the database FK would refuse it.
            await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false);
        }

        var exists = await db.ClosureDays
            .AnyAsync(c => c.Date == request.Date && c.BranchId == request.BranchId, cancellationToken)
            .ConfigureAwait(false);
        if (exists)
        {
            throw new DomainValidationException("date", ValidationCodes.Duplicate, "This day is already marked as non-working.");
        }

        var closure = new ClosureDay(RequireTenant(), request.BranchId, request.Date, request.Name);
        db.ClosureDays.Add(closure);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ClosureDayResponse(closure.Id, closure.BranchId, closure.Date, closure.Name);
    }

    public async Task DeleteClosureDayAsync(Guid closureId, CancellationToken cancellationToken)
    {
        var closure = await db.ClosureDays.SingleOrDefaultAsync(c => c.Id == closureId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
        db.ClosureDays.Remove(closure);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<Tenant> LoadTenantAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        return await db.Tenants.SingleOrDefaultAsync(t => t.Id == tenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException();
    }

    private async Task<Branch> LoadBranchAsync(Guid branchId, CancellationToken cancellationToken) =>
        await db.Branches.SingleOrDefaultAsync(b => b.Id == branchId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException();

    private Guid RequireTenant() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    private static BranchDetails ToDetails(SaveBranchRequest r) => new(r.Name, r.Address, r.City, r.Phone, r.TimeZoneId);

    private static List<OpeningInterval> ToIntervals(IReadOnlyList<OpeningIntervalDto>? hours) =>
        [.. (hours ?? []).Select(h => h.Day is >= 1 and <= 7
            ? new OpeningInterval((DayOfWeek)(h.Day % 7), h.Start, h.End)
            : throw new DomainValidationException("openingHours", ValidationCodes.Invalid, "Day must be 1 (Monday) to 7 (Sunday)."))];

    private static ClinicResponse ToResponse(Tenant t) => new(
        t.Id, t.Name, t.LegalName, t.TaxNumber, t.RegistrationNumber, t.Phone, t.Email, t.Website, t.Address, t.City,
        t.DefaultLocale, t.TimeZoneId, t.Currency);

    private static BranchResponse ToResponse(Branch b) => new(
        b.Id, b.Name, b.Address, b.City, b.Phone, b.TimeZoneId, b.IsArchived,
        [.. b.OpeningHours
            .OrderBy(h => IsoDay(h.Day)).ThenBy(h => h.Start)
            .Select(h => new OpeningIntervalDto(IsoDay(h.Day), h.Start, h.End))]);

    private static int IsoDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;
}
