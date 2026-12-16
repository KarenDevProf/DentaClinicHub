using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Catalog;

namespace DentaClinicHub.UnitTests.Catalog;

public class CatalogDomainTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Service = Guid.CreateVersion7();
    private static readonly Guid Kentron = Guid.CreateVersion7();
    private static readonly Guid Arabkir = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private static ServicePrice Price(Guid? branch, decimal amount, int daysFromNow) =>
        new(Tenant, Service, branch, amount, Now.AddDays(daysFromNow), Now);

    [Fact]
    public void Branch_price_wins_over_clinic_price_and_future_prices_wait()
    {
        List<ServicePrice> prices = [Price(null, 15000, -30), Price(null, 18000, -1), Price(Kentron, 20000, -5), Price(null, 25000, 10)];

        Assert.Equal(18000, ServicePrice.EffectiveAt(prices, null, Now)?.Amount);
        Assert.Equal(20000, ServicePrice.EffectiveAt(prices, Kentron, Now)?.Amount);
        Assert.Equal(18000, ServicePrice.EffectiveAt(prices, Arabkir, Now)?.Amount);
        Assert.Equal(25000, ServicePrice.EffectiveAt(prices, Arabkir, Now.AddDays(11))?.Amount);
        Assert.Equal(15000, ServicePrice.EffectiveAt(prices, null, Now.AddDays(-10))?.Amount);
        Assert.Null(ServicePrice.EffectiveAt(prices, null, Now.AddDays(-60)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.5)]
    [InlineData(100_000_001)]
    public void Price_is_whole_drams_in_range(decimal amount)
    {
        Assert.Equal("amount", Assert.Throws<DomainValidationException>(() => Price(null, amount, 0)).Field);
    }

    [Theory]
    [InlineData(0, null, "durationMinutes")]
    [InlineData(7, null, "durationMinutes")]
    [InlineData(485, null, "durationMinutes")]
    [InlineData(30, "A 1", "classificationCode")]
    public void Duration_and_codes_are_checked(int duration, string? code, string field)
    {
        var error = Assert.Throws<DomainValidationException>(() =>
            new DentalService(Tenant, new ServiceDetails(Guid.CreateVersion7(), "Filling", null, duration, code, null)));

        Assert.Equal(field, error.Field);
    }

    [Fact]
    public void Service_keeps_codes_and_doctors_with_own_duration()
    {
        var service = new DentalService(Tenant, new ServiceDetails(Guid.CreateVersion7(), " Filling ", null, 45, "86.10", "D-2140/1"));
        Guid a = Guid.CreateVersion7(), b = Guid.CreateVersion7();

        service.SetDoctors([(a, null), (b, 60)]);
        Assert.Equal("Filling", service.Name);
        Assert.Equal("86.10", service.ClassificationCode);
        Assert.Equal([null, 60], service.Doctors.Select(d => d.DurationMinutes));
        Assert.Equal(ValidationCodes.Duplicate, Assert.Throws<DomainValidationException>(() => service.SetDoctors([(a, null), (a, 30)])).Code);
    }

    [Fact]
    public void Ten_standard_categories_and_only_own_ones_can_be_renamed()
    {
        var standard = ServiceCategory.CreateStandard(Tenant).ToList();
        Assert.Equal(10, standard.Count);
        Assert.Throws<DomainValidationException>(() => standard[0].Rename("Talks"));

        var own = ServiceCategory.CreateCustom(Tenant, " Whitening ", 10);
        own.Rename("Aesthetics");
        Assert.Equal("Aesthetics", own.Name);
        Assert.Null(own.Code);
    }
}
