using DentClinicHub.SharedKernel;

namespace DentClinicHub.UnitTests.SharedKernel;

public class TenantIdTests
{
    [Fact]
    public void Empty_guid_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new TenantId(Guid.Empty));
    }

    [Fact]
    public void New_creates_distinct_non_empty_ids()
    {
        var a = TenantId.New();
        var b = TenantId.New();

        Assert.NotEqual(Guid.Empty, a.Value);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Ids_with_same_value_are_equal()
    {
        var value = Guid.NewGuid();

        Assert.Equal(new TenantId(value), new TenantId(value));
    }
}
