using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Catalog;

/// <summary>
/// The price of a service from a moment on, for the whole clinic (BranchId null) or one branch. Rows are never changed:
/// a new price is a new row, so the history stays. The price at a moment is the latest row that started by then —
/// the branch's own if it has one, otherwise the clinic's. Currency: AMD only, whole drams (v2.1 §3.4).
/// </summary>
public sealed class ServicePrice : Entity, ITenantOwned, IAuditable
{
    public const decimal MaxAmount = 100_000_000m;
    public const string Currency = "AMD";

    private ServicePrice()
    {
    }

    public ServicePrice(Guid tenantId, Guid serviceId, Guid? branchId, decimal amount, DateTimeOffset effectiveFromUtc, DateTimeOffset createdAtUtc)
    {
        if (amount < 0 || amount > MaxAmount || decimal.Truncate(amount) != amount)
        {
            throw new DomainValidationException("amount", ValidationCodes.Invalid, "Price must be whole drams from 0 to 100 000 000.");
        }

        TenantId = tenantId;
        ServiceId = serviceId;
        BranchId = branchId;
        Amount = amount;
        EffectiveFromUtc = effectiveFromUtc.ToUniversalTime();
        CreatedAtUtc = createdAtUtc;
    }

    public Guid TenantId { get; private set; }

    public Guid ServiceId { get; private set; }

    public Guid? BranchId { get; private set; }

    public decimal Amount { get; private set; }

    public DateTimeOffset EffectiveFromUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>The price in effect at <paramref name="atUtc"/> for a branch: its own price if set, else the clinic's.</summary>
    public static ServicePrice? EffectiveAt(IEnumerable<ServicePrice> prices, Guid? branchId, DateTimeOffset atUtc)
    {
        var started = prices.Where(p => p.EffectiveFromUtc <= atUtc).ToList();
        ServicePrice? Latest(Guid? branch) => started.Where(p => p.BranchId == branch).MaxBy(p => p.EffectiveFromUtc);
        return (branchId is null ? null : Latest(branchId)) ?? Latest(null);
    }
}
