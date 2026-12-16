using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinics;

/// <summary>
/// A dental chair: the resource the calendar books (phase 3). It keeps BranchId so that appointments can be checked
/// against the branch without a join; the database guarantees it equals the room's branch.
/// </summary>
public sealed class DentalChair : Entity, ITenantOwned, IAuditable
{
    private DentalChair()
    {
        Name = string.Empty;
    }

    public DentalChair(Guid tenantId, Guid branchId, Guid roomId, string name, int sortOrder)
    {
        TenantId = tenantId;
        BranchId = branchId;
        RoomId = roomId;
        Name = string.Empty;
        SortOrder = sortOrder;
        Rename(name);
    }

    public Guid TenantId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid RoomId { get; private set; }

    public string Name { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsArchived { get; private set; }

    public void Rename(string name) => Name = FieldRules.Required("name", name, FieldRules.ResourceNameMaxLength);

    public void MoveTo(int sortOrder) => SortOrder = sortOrder;

    public void Archive() => IsArchived = true;

    public void Restore() => IsArchived = false;
}
