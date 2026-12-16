using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Files;

namespace DentaClinicHub.UnitTests.Files;

public sealed class FileFormatTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46];
    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();
    private static readonly string[] All = [FileFormats.Jpeg, FileFormats.Png, FileFormats.Pdf];

    private static string? CodeOf(Action action) => Assert.Throws<DomainValidationException>(action).Code;

    [Fact]
    public void The_type_comes_from_the_content_and_the_name_must_agree()
    {
        Assert.Equal(FileFormats.Png, FileFormats.Check("x.PNG", 10, Png, 100, All));
        Assert.Equal(FileFormats.Jpeg, FileFormats.Check("x.jpeg", 10, Jpeg, 100, All));
        Assert.Equal(FileFormats.Jpeg, FileFormats.Check("x.jpg", 10, Jpeg, 100, All));
        Assert.Equal(FileFormats.Pdf, FileFormats.Check("x.pdf", 10, Pdf, 100, All));

        Assert.Equal(ValidationCodes.UnsupportedFormat, CodeOf(() => FileFormats.Check("x.jpg", 10, Png, 100, All)));
        Assert.Equal(ValidationCodes.UnsupportedFormat, CodeOf(() => FileFormats.Check("x.png", 10, "GIF89a.."u8.ToArray(), 100, All)));
        Assert.Equal(ValidationCodes.UnsupportedFormat, CodeOf(() => FileFormats.Check("x.png", 10, "%PDF"u8.ToArray(), 100, All)));
        Assert.Equal(ValidationCodes.UnsupportedFormat, CodeOf(() => FileFormats.Check("logo.pdf", 10, Pdf, 100, [FileFormats.Jpeg, FileFormats.Png])));
    }

    [Fact]
    public void Empty_and_too_large_files_are_refused()
    {
        Assert.Equal(ValidationCodes.Required, CodeOf(() => FileFormats.Check("x.png", 0, [], 100, All)));
        Assert.Equal(ValidationCodes.TooLarge, CodeOf(() => FileFormats.Check("x.png", 101, Png, 100, All)));
        Assert.Equal(FileFormats.Png, FileFormats.Check("x.png", 100, Png, 100, All));
    }

    [Theory]
    [InlineData("..\\..\\etc\\passwd.png", "passwd.png")]
    [InlineData("C:\\Users\\a\\Desktop\\scan 1.pdf", "scan 1.pdf")]
    [InlineData("a\"<b>\u0001.jpg", "ab.jpg")]
    [InlineData("/", "file")]
    [InlineData(null, "file")]
    public void Names_are_made_safe(string? name, string expected) => Assert.Equal(expected, FileFormats.SafeName(name));

    [Fact]
    public void A_long_name_keeps_its_end_and_extension()
    {
        var safe = FileFormats.SafeName(new string('a', 300) + ".png");
        Assert.Equal(200, safe.Length);
        Assert.EndsWith(".png", safe, StringComparison.Ordinal);
    }

    [Fact]
    public void The_scan_result_is_set_once_and_a_withdrawn_file_is_not_given_out()
    {
        var file = new PatientFile(Guid.NewGuid(), Guid.NewGuid(), null, 36, PatientFileCategory.Xray, "protected", FileFormats.Png, 10, "hash", null, Now);
        Assert.False(file.IsAvailable);
        Assert.True(file.SetScanResult(ScanStatus.Clean, null, Now));
        Assert.False(file.SetScanResult(ScanStatus.Infected, "X", Now)); // a late duplicate changes nothing
        Assert.True(file.IsAvailable);

        Assert.Equal("reason", Assert.Throws<DomainValidationException>(() => file.Withdraw(" ", null, Now)).Field);
        file.Withdraw("Wrong patient", null, Now);
        Assert.False(file.IsAvailable);
        Assert.Equal(ValidationCodes.InvalidTransition, CodeOf(() => file.Withdraw("Again", null, Now)));
    }

    [Fact]
    public void A_file_is_linked_to_a_real_tooth_and_category()
    {
        Assert.Equal("tooth", Assert.Throws<DomainValidationException>(() =>
            new PatientFile(Guid.NewGuid(), Guid.NewGuid(), null, 19, PatientFileCategory.Xray, "p", FileFormats.Png, 1, "h", null, Now)).Field);
        Assert.Equal("category", Assert.Throws<DomainValidationException>(() =>
            new PatientFile(Guid.NewGuid(), Guid.NewGuid(), null, null, (PatientFileCategory)9, "p", FileFormats.Png, 1, "h", null, Now)).Field);
    }
}
