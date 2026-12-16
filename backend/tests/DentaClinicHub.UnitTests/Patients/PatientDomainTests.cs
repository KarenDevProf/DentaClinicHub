using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Patients;

namespace DentaClinicHub.UnitTests.Patients;

public class PatientDomainTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly DateOnly Today = new(2027, 3, 1);
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private static PatientDetails Details(string? phone = null, DateOnly? dob = null, string language = "hy-AM") =>
        new("Anna", "Petrosyan", null, dob, null, phone, null, null, language, null, null);

    [Theory]
    [InlineData("Պետրոսյան", "Петросян", "Petrosyan")]
    [InlineData("Հովհաննիսյան", "Ованнисян", "Hovhannisyan")]
    [InlineData("Ոսկանյան", "Восканян", "Voskanyan")]
    [InlineData("Խաչատրյան", "Хачатрян", "Khachatryan")]
    [InlineData("Կարեն", "Карен", "Karen")]
    [InlineData("Երեմյան", "Еремян", "Yeremyan")]
    [InlineData("Գրիգորյան", "Григорян", "Grigoryan")]
    public void The_same_name_in_three_scripts_has_one_search_key(string armenian, string russian, string latin)
    {
        var key = NameSearch.Key(latin);

        Assert.NotEmpty(key);
        Assert.Equal(key, NameSearch.Key(armenian));
        Assert.Equal(key, NameSearch.Key(russian));
        Assert.Equal(key, NameSearch.Key(latin.ToUpperInvariant()));
    }

    [Fact]
    public void A_part_of_the_name_matches_inside_the_full_key()
    {
        var patient = new Patient(Tenant, 1, Details(), Today, Now);

        Assert.Contains(NameSearch.Key("Петро"), patient.SearchKey, StringComparison.Ordinal);
        Assert.Contains(NameSearch.Key("Աննա"), patient.SearchKey, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("077 123456", "+37477123456")]
    [InlineData("(010) 12-34-56", "+37410123456")]
    [InlineData("77123456", "+37477123456")]
    [InlineData("+374 77 123456", "+37477123456")]
    [InlineData("0037477123456", "+37477123456")]
    [InlineData("374 77 123456", "+37477123456")]
    [InlineData("+7 916 123 45 67", "+79161234567")]
    public void Phones_are_stored_in_E164_with_Armenia_as_default(string input, string expected)
    {
        var patient = new Patient(Tenant, 1, Details(input), Today, Now);

        Assert.Equal(expected, patient.Phone);
        Assert.Equal(expected[1..], patient.PhoneDigits);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("call me")]
    [InlineData("+0 123 4567")]
    public void Wrong_phones_are_rejected(string input)
    {
        var error = Assert.Throws<DomainValidationException>(() => new Patient(Tenant, 1, Details(input), Today, Now));
        Assert.Equal("phone", error.Field);
    }

    [Fact]
    public void Birth_date_in_the_future_and_unknown_language_are_rejected()
    {
        Assert.Equal("dateOfBirth", Assert.Throws<DomainValidationException>(() => new Patient(Tenant, 1, Details(dob: Today.AddDays(1)), Today, Now)).Field);
        Assert.Equal("preferredLanguage", Assert.Throws<DomainValidationException>(() => new Patient(Tenant, 1, Details(language: "de-DE"), Today, Now)).Field);
    }

    [Theory]
    [InlineData("1234567890", "1234567890")]
    [InlineData(" 12345 67890 ", "1234567890")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Public_services_number_is_ten_digits(string? input, string? expected) =>
        Assert.Equal(expected, Patient.ValidatePublicServicesNumber(input));

    [Fact]
    public void Public_services_number_with_letters_is_rejected() =>
        Assert.Throws<DomainValidationException>(() => Patient.ValidatePublicServicesNumber("12345abcde"));
}
