using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Scheduling;
using DentaClinicHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Scheduling;

/// <summary>The doctors and chairs a branch can book: shared by the booking form and the calendar.</summary>
internal static class BranchResources
{
    /// <summary>Active members with the Doctor role whose profile includes the branch, by name.</summary>
    public static async Task<List<CalendarDoctorDto>> DoctorsAsync(IAppDbContext db, Guid branchId, CancellationToken cancellationToken)
    {
        var doctorRoleIds = await db.Roles.Where(r => r.Code == RoleTemplates.Doctor).Select(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await (from m in db.Memberships.AsNoTracking()
                      join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                      join e in db.Employees.AsNoTracking() on m.Id equals e.MembershipId
                      where m.Status == MembershipStatus.Active
                            && m.Roles.Any(r => doctorRoleIds.Contains(r.RoleId))
                            && e.Branches.Any(b => b.BranchId == branchId)
                      orderby u.DisplayName
                      select new CalendarDoctorDto(m.Id, u.DisplayName, e.CalendarColor)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Active chairs of active rooms, by room and order.</summary>
    public static async Task<List<BookingChairDto>> ChairsAsync(IAppDbContext db, Guid branchId, CancellationToken cancellationToken) =>
        await (from c in db.DentalChairs.AsNoTracking()
               join r in db.Rooms.AsNoTracking() on c.RoomId equals r.Id
               where c.BranchId == branchId && !c.IsArchived && !r.IsArchived
               orderby r.Name, c.SortOrder
               select new BookingChairDto(c.Id, c.Name, r.Name)).ToListAsync(cancellationToken).ConfigureAwait(false);
}
