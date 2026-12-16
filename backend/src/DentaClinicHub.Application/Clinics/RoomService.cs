using DentaClinicHub.Application.Common;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinics;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Application.Clinics;

/// <summary>Rooms of a branch and the dental chairs in them (task 2.2). Archived instead of deleted.</summary>
public sealed class RoomService(IAppDbContext db, ITenantContext tenantContext)
{
    /// <summary>Rooms of the branch with their chairs, in display order; archived ones last.</summary>
    public async Task<IReadOnlyList<RoomResponse>> GetRoomsAsync(Guid branchId, CancellationToken cancellationToken)
    {
        await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false);
        var rooms = await db.Rooms.AsNoTracking()
            .Where(r => r.BranchId == branchId)
            .OrderBy(r => r.IsArchived).ThenBy(r => r.SortOrder).ThenBy(r => r.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var chairs = await db.DentalChairs.AsNoTracking()
            .Where(c => c.BranchId == branchId)
            .OrderBy(c => c.IsArchived).ThenBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var byRoom = chairs.ToLookup(c => c.RoomId);
        return [.. rooms.Select(r => ToResponse(r, byRoom[r.Id]))];
    }

    public async Task<RoomResponse> CreateRoomAsync(Guid branchId, SaveRoomRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var branch = await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false);
        if (branch.IsArchived)
        {
            throw new DomainValidationException("branch", ValidationCodes.Archived, "Rooms cannot be added to an archived branch.");
        }

        var next = await db.Rooms.Where(r => r.BranchId == branchId).MaxAsync(r => (int?)r.SortOrder, cancellationToken).ConfigureAwait(false) ?? -1;
        var room = new Room(RequireTenant(), branchId, request.Name, ParseKind(request.Kind), next + 1);
        await EnsureUniqueRoomNameAsync(room, cancellationToken).ConfigureAwait(false);
        db.Rooms.Add(room);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(room, []);
    }

    public async Task<RoomResponse> UpdateRoomAsync(Guid roomId, SaveRoomRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var room = await LoadRoomAsync(roomId, cancellationToken).ConfigureAwait(false);
        room.Update(request.Name, ParseKind(request.Kind));
        await EnsureUniqueRoomNameAsync(room, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await RoomWithChairsAsync(room, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A room with active chairs cannot be archived: archive or move the chairs first.</summary>
    public async Task<RoomResponse> SetRoomArchivedAsync(Guid roomId, bool archived, CancellationToken cancellationToken)
    {
        var room = await LoadRoomAsync(roomId, cancellationToken).ConfigureAwait(false);
        if (archived && !room.IsArchived)
        {
            if (await db.DentalChairs.AnyAsync(c => c.RoomId == roomId && !c.IsArchived, cancellationToken).ConfigureAwait(false))
            {
                throw new DomainValidationException("room", ValidationCodes.HasActiveChairs, "Archive the chairs of the room first.");
            }

            room.Archive();
        }
        else if (!archived && room.IsArchived)
        {
            await EnsureBranchActiveAsync(room.BranchId, cancellationToken).ConfigureAwait(false);
            room.Restore();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await RoomWithChairsAsync(room, cancellationToken).ConfigureAwait(false);
    }

    public async Task ReorderRoomsAsync(Guid branchId, ReorderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false);
        var rooms = await db.Rooms.Where(r => r.BranchId == branchId).ToListAsync(cancellationToken).ConfigureAwait(false);
        Reorder(rooms, request.Ids, r => r.Id, (r, i) => r.MoveTo(i));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ChairResponse> CreateChairAsync(Guid roomId, SaveChairRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var room = await LoadRoomAsync(roomId, cancellationToken).ConfigureAwait(false);
        if (room.IsArchived)
        {
            throw new DomainValidationException("room", ValidationCodes.Archived, "Chairs cannot be added to an archived room.");
        }

        var next = await db.DentalChairs.Where(c => c.RoomId == roomId).MaxAsync(c => (int?)c.SortOrder, cancellationToken).ConfigureAwait(false) ?? -1;
        var chair = new DentalChair(RequireTenant(), room.BranchId, room.Id, request.Name, next + 1);
        await EnsureUniqueChairNameAsync(chair, cancellationToken).ConfigureAwait(false);
        db.DentalChairs.Add(chair);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(chair);
    }

    public async Task<ChairResponse> RenameChairAsync(Guid chairId, SaveChairRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chair = await LoadChairAsync(chairId, cancellationToken).ConfigureAwait(false);
        chair.Rename(request.Name);
        await EnsureUniqueChairNameAsync(chair, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(chair);
    }

    public async Task<ChairResponse> SetChairArchivedAsync(Guid chairId, bool archived, CancellationToken cancellationToken)
    {
        var chair = await LoadChairAsync(chairId, cancellationToken).ConfigureAwait(false);
        if (archived)
        {
            chair.Archive();
        }
        else if (chair.IsArchived)
        {
            var room = await LoadRoomAsync(chair.RoomId, cancellationToken).ConfigureAwait(false);
            if (room.IsArchived)
            {
                throw new DomainValidationException("room", ValidationCodes.Archived, "Restore the room first.");
            }

            chair.Restore();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToResponse(chair);
    }

    public async Task ReorderChairsAsync(Guid roomId, ReorderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LoadRoomAsync(roomId, cancellationToken).ConfigureAwait(false);
        var chairs = await db.DentalChairs.Where(c => c.RoomId == roomId).ToListAsync(cancellationToken).ConfigureAwait(false);
        Reorder(chairs, request.Ids, c => c.Id, (c, i) => c.MoveTo(i));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void Reorder<T>(List<T> items, IReadOnlyList<Guid>? ids, Func<T, Guid> id, Action<T, int> move)
    {
        var order = ids ?? [];
        if (order.Count != items.Count || order.Distinct().Count() != order.Count || !items.All(i => order.Contains(id(i))))
        {
            throw new DomainValidationException("ids", ValidationCodes.Invalid, "The new order must list every item exactly once.");
        }

        foreach (var item in items)
        {
            move(item, order.ToList().IndexOf(id(item)));
        }
    }

    private async Task EnsureUniqueRoomNameAsync(Room room, CancellationToken cancellationToken)
    {
        if (await db.Rooms.AnyAsync(r => r.Id != room.Id && r.BranchId == room.BranchId && r.Name == room.Name, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("name", ValidationCodes.Duplicate, "A room with this name already exists in the branch.");
        }
    }

    private async Task EnsureUniqueChairNameAsync(DentalChair chair, CancellationToken cancellationToken)
    {
        if (await db.DentalChairs.AnyAsync(c => c.Id != chair.Id && c.BranchId == chair.BranchId && c.Name == chair.Name, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainValidationException("name", ValidationCodes.Duplicate, "A chair with this name already exists in the branch.");
        }
    }

    private async Task EnsureBranchActiveAsync(Guid branchId, CancellationToken cancellationToken)
    {
        if ((await LoadBranchAsync(branchId, cancellationToken).ConfigureAwait(false)).IsArchived)
        {
            throw new DomainValidationException("branch", ValidationCodes.Archived, "Restore the branch first.");
        }
    }

    private async Task<RoomResponse> RoomWithChairsAsync(Room room, CancellationToken cancellationToken)
    {
        var chairs = await db.DentalChairs.AsNoTracking()
            .Where(c => c.RoomId == room.Id)
            .OrderBy(c => c.IsArchived).ThenBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ToResponse(room, chairs);
    }

    private async Task<Branch> LoadBranchAsync(Guid branchId, CancellationToken cancellationToken) =>
        await db.Branches.SingleOrDefaultAsync(b => b.Id == branchId, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException();

    private async Task<Room> LoadRoomAsync(Guid roomId, CancellationToken cancellationToken) =>
        await db.Rooms.SingleOrDefaultAsync(r => r.Id == roomId, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException();

    private async Task<DentalChair> LoadChairAsync(Guid chairId, CancellationToken cancellationToken) =>
        await db.DentalChairs.SingleOrDefaultAsync(c => c.Id == chairId, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException();

    private Guid RequireTenant() =>
        tenantContext.TenantId ?? throw new InvalidOperationException("Tenant context is not set.");

    private static RoomKind ParseKind(string? kind) =>
        Enum.TryParse<RoomKind>(kind, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(kind, out _)
            ? parsed
            : throw new DomainValidationException("kind", ValidationCodes.Invalid, "Kind must be Treatment, Surgery, XRay or Other.");

    private static RoomResponse ToResponse(Room r, IEnumerable<DentalChair> chairs) =>
        new(r.Id, r.BranchId, r.Name, r.Kind.ToString(), r.IsArchived, [.. chairs.Select(ToResponse)]);

    private static ChairResponse ToResponse(DentalChair c) => new(c.Id, c.RoomId, c.Name, c.IsArchived);
}
