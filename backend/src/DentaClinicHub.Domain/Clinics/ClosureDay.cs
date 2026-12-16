using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Clinics;

/// <summary>A holiday or other non-working day. BranchId null means every branch of the clinic is closed.</summary>
public sealed class ClosureDay : Entity, ITenantOwned, IAuditable
{
    private ClosureDay()
    {
        Name = string.Empty;
    }

    public ClosureDay(Guid tenantId, Guid? branchId, DateOnly date, string name)
    {
        TenantId = tenantId;
        BranchId = branchId;
        Date = date;
        Name = FieldRules.Required("name", name, FieldRules.NameMaxLength);
    }

    public Guid TenantId { get; private set; }

    public Guid? BranchId { get; private set; }

    /// <summary>Calendar date in the branch's time zone.</summary>
    public DateOnly Date { get; private set; }

    public string Name { get; private set; }
}
