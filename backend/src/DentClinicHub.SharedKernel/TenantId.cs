namespace DentClinicHub.SharedKernel;

/// <summary>Identifier of a tenant (clinic organization). Never empty.</summary>
public readonly record struct TenantId
{
    public TenantId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("TenantId must not be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static TenantId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
