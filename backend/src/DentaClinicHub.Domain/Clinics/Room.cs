using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinics;

/// <summary>A treatment room (cabinet) in a branch. Archived instead of deleted: appointments will refer to its chairs.</summary>
public sealed class Room : Entity, ITenantOwned, IAuditable
{
    private Room()
    {
        Name = string.Empty;
    }

    public Room(Guid tenantId, Guid branchId, string name, RoomKind kind, int sortOrder)
    {
        TenantId = tenantId;
        BranchId = branchId;
        Name = string.Empty;
        SortOrder = sortOrder;
        Update(name, kind);
    }

    public Guid TenantId { get; private set; }

    public Guid BranchId { get; private set; }

    public string Name { get; private set; }

    public RoomKind Kind { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsArchived { get; private set; }

    public void Update(string name, RoomKind kind)
    {
        Name = FieldRules.Required("name", name, FieldRules.ResourceNameMaxLength);
        Kind = Enum.IsDefined(kind) ? kind : throw new DomainValidationException("kind", ValidationCodes.Invalid, "Unknown room kind.");
    }

    public void MoveTo(int sortOrder) => SortOrder = sortOrder;

    public void Archive() => IsArchived = true;

    public void Restore() => IsArchived = false;
}

public enum RoomKind
{
    Treatment = 0,
    Surgery = 1,
    XRay = 2,
    Other = 3,
}
