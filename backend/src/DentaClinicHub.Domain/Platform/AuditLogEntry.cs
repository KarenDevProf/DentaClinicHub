using DentaClinicHub.SharedKernel;

namespace DentaClinicHub.Domain.Platform;

/// <summary>
/// Append-only audit record (spec section 22). Holds ids, action and names of changed properties — never values,
/// medical payloads or personal data.
/// </summary>
public sealed class AuditLogEntry : ITenantOwned
{
    public const int ActionMaxLength = 100;
    public const int EntityTypeMaxLength = 100;

    private AuditLogEntry()
    {
        Action = string.Empty;
        EntityType = string.Empty;
    }

    public AuditLogEntry(
        Guid tenantId,
        Guid? userId,
        string action,
        string entityType,
        string? entityId,
        DateTimeOffset occurredAtUtc,
        string? correlationId,
        string? changedProperties)
    {
        TenantId = tenantId;
        UserId = userId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        OccurredAtUtc = occurredAtUtc;
        CorrelationId = correlationId;
        ChangedProperties = changedProperties;
    }

    public long Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid? UserId { get; private set; }

    public string Action { get; private set; }

    public string EntityType { get; private set; }

    public string? EntityId { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public string? CorrelationId { get; private set; }

    /// <summary>Comma-separated property names for updates. No values.</summary>
    public string? ChangedProperties { get; private set; }
}
