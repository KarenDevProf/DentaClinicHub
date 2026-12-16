namespace DentaClinicHub.Domain.Files;

/// <summary>
/// The allowed file formats (task 4.6, spec 22): JPEG, PNG and PDF. The type is taken from the first bytes of the
/// content, never from the browser's claim; the name's extension must agree with it.
/// </summary>
public static class FileFormats
{
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";
    public const string Pdf = "application/pdf";

    /// <summary>Medical files: 20 MB, enough for an intraoral photo or a scanned X-ray.</summary>
    public const long MaxPatientFileBytes = 20 * 1024 * 1024;

    /// <summary>Clinic logo: 1 MB, JPEG or PNG.</summary>
    public const long MaxLogoBytes = 1024 * 1024;

    /// <summary>Bytes read to recognise a format.</summary>
    public const int HeaderLength = 8;

    private static readonly Dictionary<string, string[]> Extensions = new(StringComparer.Ordinal)
    {
        [Jpeg] = [".jpg", ".jpeg"],
        [Png] = [".png"],
        [Pdf] = [".pdf"],
    };

    /// <summary>The format of the content by its signature, or null if it is none of the allowed ones.</summary>
    public static string? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return Jpeg;
        }

        if (header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return Png;
        }

        return header.Length >= 5 && header[..5].SequenceEqual("%PDF-"u8) ? Pdf : null;
    }

    /// <summary>
    /// Checks the name, size and content of an upload and returns the real content type. A wrong format, a name whose
    /// extension does not match the content, an empty or too large file are refused with a field error.
    /// </summary>
    public static string Check(string? fileName, long size, ReadOnlySpan<byte> header, long maxBytes, IReadOnlyCollection<string> allowed)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        if (size <= 0)
        {
            throw new DomainValidationException("file", ValidationCodes.Required, "The file is empty.");
        }

        if (size > maxBytes)
        {
            throw new DomainValidationException("file", ValidationCodes.TooLarge, $"At most {maxBytes / 1024 / 1024} MB.");
        }

        var type = Detect(header);
        if (type is null || !allowed.Contains(type))
        {
            throw new DomainValidationException("file", ValidationCodes.UnsupportedFormat, "Only " + string.Join(", ", allowed) + ".");
        }

        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        return Extensions[type].Contains(extension)
            ? type
            : throw new DomainValidationException("file", ValidationCodes.UnsupportedFormat, "The file name does not match its content.");
    }

    /// <summary>A name safe to show and to send back: the last path part, no control or path characters, at most 200 characters.</summary>
    public static string SafeName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/'));
        var clean = new string([.. name.Where(c => !char.IsControl(c) && c is not ('/' or '"' or '<' or '>' or ':' or '*' or '?' or '|'))]).Trim();
        if (clean.Length == 0)
        {
            clean = "file";
        }

        return clean.Length <= 200 ? clean : clean[^200..];
    }
}

/// <summary>Virus check of an uploaded object. Until it is Clean the content is never given out.</summary>
public enum ScanStatus
{
    Pending = 0,
    Clean = 1,
    Infected = 2,

    /// <summary>The scanner could not check it (e.g. unreadable archive); kept back like an infected file.</summary>
    Failed = 3,
}
