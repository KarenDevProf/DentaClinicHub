using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.Domain.Tenancy;

namespace DentaClinicHub.UnitTests.Clinics;

public class ClinicDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static OpeningInterval Open(DayOfWeek day, int from, int to) => new(day, new TimeOnly(from, 0), new TimeOnly(to, 0));

    private static ClinicDetails Details(string? taxNumber = null, string? phone = null, string? email = null, string? website = null, string locale = "hy-AM") =>
        new("Demo Dental", "Demo Dental LLC", taxNumber, null, phone, email, website, "1 Demo Street", "Yerevan", locale);

    [Fact]
    public void Opening_hours_with_a_lunch_break_are_ordered()
    {
        var hours = OpeningInterval.Normalize([Open(DayOfWeek.Monday, 14, 19), Open(DayOfWeek.Monday, 9, 13), Open(DayOfWeek.Saturday, 10, 15)]);

        Assert.Equal([Open(DayOfWeek.Monday, 9, 13), Open(DayOfWeek.Monday, 14, 19), Open(DayOfWeek.Saturday, 10, 15)], hours);
    }

    [Fact]
    public void Touching_periods_do_not_overlap_because_intervals_are_half_open()
    {
        var hours = OpeningInterval.Normalize([Open(DayOfWeek.Tuesday, 9, 13), Open(DayOfWeek.Tuesday, 13, 18)]);

        Assert.Equal(2, hours.Count);
    }

    [Fact]
    public void Overlapping_periods_are_rejected()
    {
        var error = Assert.Throws<DomainValidationException>(() =>
            OpeningInterval.Normalize([Open(DayOfWeek.Monday, 9, 14), Open(DayOfWeek.Monday, 13, 18)]));

        Assert.Equal(("openingHours", ValidationCodes.Overlap), (error.Field, error.Code));
    }

    [Theory]
    [InlineData(10, 10)]
    [InlineData(18, 9)]
    public void A_period_must_start_before_it_ends(int from, int to)
    {
        var error = Assert.Throws<DomainValidationException>(() => OpeningInterval.Normalize([Open(DayOfWeek.Friday, from, to)]));

        Assert.Equal(ValidationCodes.Invalid, error.Code);
    }

    [Fact]
    public void At_most_four_periods_a_day()
    {
        Assert.Throws<DomainValidationException>(() => OpeningInterval.Normalize(
            [Open(DayOfWeek.Monday, 8, 9), Open(DayOfWeek.Monday, 10, 11), Open(DayOfWeek.Monday, 12, 13), Open(DayOfWeek.Monday, 14, 15), Open(DayOfWeek.Monday, 16, 17)]));
    }

    [Theory]
    [InlineData("taxNumber", "0123456")]
    [InlineData("taxNumber", "0123456A")]
    [InlineData("phone", "call me")]
    [InlineData("email", "not-an-email")]
    [InlineData("website", "ftp://demo.example")]
    public void Clinic_details_with_invalid_values_are_rejected_with_the_field(string field, string value)
    {
        var tenant = new Tenant("Demo Dental", Now);
        var details = field switch
        {
            "taxNumber" => Details(taxNumber: value),
            "phone" => Details(phone: value),
            "email" => Details(email: value),
            _ => Details(website: value),
        };

        var error = Assert.Throws<DomainValidationException>(() => tenant.UpdateDetails(details));

        Assert.Equal((field, ValidationCodes.Invalid), (error.Field, error.Code));
    }

    [Fact]
    public void Clinic_details_are_trimmed_and_empty_values_become_null()
    {
        var tenant = new Tenant("Demo Dental", Now);

        tenant.UpdateDetails(Details(taxNumber: " 01234567 ", phone: "+374 10 000000", email: "  ", website: "https://demo.example", locale: "ru-RU"));

        Assert.Equal("01234567", tenant.TaxNumber);
        Assert.Equal("+374 10 000000", tenant.Phone);
        Assert.Null(tenant.Email);
        Assert.Equal("ru-RU", tenant.DefaultLocale);
    }

    [Fact]
    public void Only_supported_languages_can_be_the_default()
    {
        var tenant = new Tenant("Demo Dental", Now);

        var error = Assert.Throws<DomainValidationException>(() => tenant.UpdateDetails(Details(locale: "de-DE")));

        Assert.Equal("defaultLocale", error.Field);
    }

    [Fact]
    public void Branch_requires_a_name_and_a_known_time_zone()
    {
        var tenantId = Guid.CreateVersion7();

        Assert.Equal("name", Assert.Throws<DomainValidationException>(() =>
            new Branch(tenantId, new BranchDetails("  ", null, null, null, null), null, Now)).Field);
        Assert.Equal("timeZoneId", Assert.Throws<DomainValidationException>(() =>
            new Branch(tenantId, new BranchDetails("Main", null, null, null, "Mars/Olympus"), null, Now)).Field);

        var branch = new Branch(tenantId, new BranchDetails("Main", null, null, null, null), null, Now);
        Assert.Equal("Asia/Yerevan", branch.TimeZoneId);
        Assert.Empty(branch.OpeningHours);
    }
}
