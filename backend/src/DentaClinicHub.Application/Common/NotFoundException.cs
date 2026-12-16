namespace DentaClinicHub.Application.Common;

/// <summary>The resource does not exist or the caller may not know it exists. Mapped to 404.</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException()
        : base("Resource not found.")
    {
    }

    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
