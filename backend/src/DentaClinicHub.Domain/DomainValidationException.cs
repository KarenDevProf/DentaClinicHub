using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain;

/// <summary>
/// Invalid input for a business operation. Mapped to 400. <see cref="Field"/> and <see cref="Code"/> let the UI show a
/// translated message next to the right field (codes are listed in <see cref="ValidationCodes"/>).
/// </summary>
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

    public DomainValidationException(string field, string code, string message)
        : base(message)
    {
        Field = field;
        Code = code;
    }

    /// <summary>Request field in camelCase, e.g. "taxNumber" or "openingHours".</summary>
    public string? Field { get; }

    public string? Code { get; }
}

/// <summary>Stable validation codes returned to clients as ProblemDetails extensions.</summary>
public static class ValidationCodes
{
    public const string Required = "required";
    public const string TooLong = "tooLong";
    public const string Invalid = "invalid";
    public const string Overlap = "overlap";
    public const string Duplicate = "duplicate";
    public const string LastActiveBranch = "lastActiveBranch";
    public const string Archived = "archived";
    public const string HasActiveChairs = "hasActiveChairs";

    /// <summary>The change would leave the clinic without an active owner.</summary>
    public const string LastOwner = "lastOwner";

    /// <summary>A member cannot disable their own access.</summary>
    public const string Self = "self";

    /// <summary>A doctor's work period lies outside the opening hours of its branch.</summary>
    public const string OutsideOpeningHours = "outsideOpeningHours";

    /// <summary>The doctor is not assigned to this branch (employee profile).</summary>
    public const string NotAssigned = "notAssigned";

    /// <summary>The operation is only for members with the Doctor role.</summary>
    public const string NotDoctor = "notDoctor";

    /// <summary>The doctor still has work periods in a branch being removed from the profile.</summary>
    public const string HasShifts = "hasShifts";

    /// <summary>A category still has active services.</summary>
    public const string HasActiveServices = "hasActiveServices";

    /// <summary>A price already in effect is history and cannot be deleted.</summary>
    public const string AlreadyEffective = "alreadyEffective";

    /// <summary>Only a minor patient has representatives.</summary>
    public const string NotMinor = "notMinor";

    /// <summary>A representative must be an adult.</summary>
    public const string GuardianMinor = "guardianMinor";

    /// <summary>A representative without confirmed authority cannot sign for the patient.</summary>
    public const string AuthorityNotConfirmed = "authorityNotConfirmed";

    /// <summary>A minor's consent must be signed by a representative.</summary>
    public const string GuardianRequired = "guardianRequired";

    /// <summary>Too many items of this kind.</summary>
    public const string TooMany = "tooMany";

    /// <summary>The record is referenced by history and cannot be removed.</summary>
    public const string InUse = "inUse";

    /// <summary>The time is already in the past.</summary>
    public const string InPast = "inPast";

    /// <summary>The doctor does not provide this service (see the service's doctors).</summary>
    public const string NotProvided = "notProvided";

    /// <summary>The same Idempotency-Key was used for a different request.</summary>
    public const string IdempotencyKeyReused = "idempotencyKeyReused";

    /// <summary>The status change is not allowed from the current status.</summary>
    public const string InvalidTransition = "invalidTransition";

    /// <summary>The visit cannot be completed while its clinical note is a draft (task 4.2).</summary>
    public const string NotFinalized = "notFinalized";

    /// <summary>The visit was not started in the system (no encounter).</summary>
    public const string NotStarted = "notStarted";

    /// <summary>The values exclude each other (e.g. a tooth marked both healthy and decayed, task 4.3).</summary>
    public const string Contradictory = "contradictory";

    /// <summary>Nothing matches the given reference (an imported card number, a doctor's name).</summary>
    public const string NotFound = "notFound";

    /// <summary>The reference matches more than one record (e.g. a phone shared by several patients).</summary>
    public const string Ambiguous = "ambiguous";

    /// <summary>The action is allowed only later (e.g. a no-show after the start time).</summary>
    public const string TooEarly = "tooEarly";

    /// <summary>The uploaded file is bigger than allowed (task 4.6).</summary>
    public const string TooLarge = "tooLarge";

    /// <summary>The file is not one of the allowed formats, or its name does not match its content.</summary>
    public const string UnsupportedFormat = "unsupportedFormat";

    /// <summary>The file has not passed the virus check yet (or did not pass it).</summary>
    public const string NotScanned = "notScanned";
}
