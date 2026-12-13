using AssetHub.Domain.Enums;

namespace AssetHub.Application.Abstractions;

/*
 * Appends to the audit trail. Calls are made from inside the same unit of work as the change
 * they describe, so an audit row and its changes either both land or neither does
 */
public interface IAuditWriter
{
    Task WriteAsync(string entityType, string entityId, AuditAction action, string summary, object? changes = null, CancellationToken cancellationToken = default);
}
