using AssetHub.Domain.Enums;

namespace AssetHub.Domain.Entities;
public class AuditLogEntry
{
    public long Id { get; set; }
    //Logical type name, e.g. "Asset" or "MaintenanceRecord".
    public string EntityType { get; set; } = string.Empty;
    //Stringified key so a single table can cover int and Guid keyed entities.
    public string EntityId { get; set; } = string.Empty;
    public AuditAction Action { get; set; }
    public string Summary { get; set; } = string.Empty;
    //JSON payload of the before/after values, when the action carries a diff.
    public string? Changes { get; set; }
    public Guid? PerformedByUserId { get; set; }
    public string PerformedByUserName { get; set; } = string.Empty;
    //Ties the entry back to the HTTP request that caused it, for log correlation.
    public string? CorrelationId { get; set; }
    public DateTime OccurredUtc { get; set; }
}
