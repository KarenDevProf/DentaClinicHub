using DentClinicHub.SharedKernel;

namespace DentClinicHub.Domain;

/// <summary>Invalid input for a business operation. Mapped to 400.</summary>
public sealed class DomainValidationException : DomainException
{
    public DomainValidationException()
    {
    }

    public DomainValidationException(string message)
        : base(message)
    {
    }

    public DomainValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
