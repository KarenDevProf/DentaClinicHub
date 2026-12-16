using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Clinics;

/// <summary>
/// What a new clinic still has to fill in before it can take appointments (task 2.6). Each step is a fact about the
/// clinic's data, so the checklist is always current and the frontend only shows it.
/// </summary>
public sealed class SetupStatusService(IAppDbContext db, ITenantContext tenantContext)
{
    public const string ClinicDetails = "clinicDetails";
    public const string BranchHours = "branchHours";
    public const string Chairs = "chairs";
    public const string Doctors = "doctors";
    public const string DoctorSchedules = "doctorSchedules";
    public const string ServicePrices = "servicePrices";

    public async Task<SetupStatusResponse> GetAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

        // Legal name and ՀՎՀՀ are needed for invoices and fiscal receipts (phase 5).
        var detailsDone = await db.Tenants.AnyAsync(
            t => t.Id == tenantId && t.LegalName != null && t.TaxNumber != null, cancellationToken).ConfigureAwait(false);

        // Opening hours live in a JSON column; a clinic has a handful of branches, so check them in memory.
        var branches = await db.Branches.AsNoTracking().Where(b => !b.IsArchived).ToListAsync(cancellationToken).ConfigureAwait(false);
        var activeBranchIds = branches.Select(b => b.Id).ToList();
        var hoursDone = branches.Any(b => b.OpeningHours.Count > 0);

        var chairsDone = await db.DentalChairs.AnyAsync(
            c => !c.IsArchived && activeBranchIds.Contains(c.BranchId)
                 && db.Rooms.Any(r => r.Id == c.RoomId && !r.IsArchived), cancellationToken).ConfigureAwait(false);

        // Invited doctors count: the owner can prepare their schedule before they accept the invitation.
        var doctorIds = await db.Memberships
            .Where(m => m.Status != MembershipStatus.Disabled
                        && m.Roles.Any(mr => db.Roles.Any(r => r.Id == mr.RoleId && r.Code == RoleTemplates.Doctor)))
            .Select(m => m.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var schedulesDone = doctorIds.Count > 0 && await db.DoctorShifts.AnyAsync(
            s => doctorIds.Contains(s.MembershipId) && activeBranchIds.Contains(s.BranchId), cancellationToken).ConfigureAwait(false);

        var pricesDone = await db.Services.AnyAsync(
            s => !s.IsArchived && db.ServicePrices.Any(p => p.ServiceId == s.Id), cancellationToken).ConfigureAwait(false);

        SetupStepResponse[] steps =
        [
            new(ClinicDetails, detailsDone),
            new(BranchHours, hoursDone),
            new(Chairs, chairsDone),
            new(Doctors, doctorIds.Count > 0),
            new(DoctorSchedules, schedulesDone),
            new(ServicePrices, pricesDone),
        ];
        return new SetupStatusResponse(steps.All(s => s.Done), steps);
    }
}
