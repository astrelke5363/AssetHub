using AssetHub.Domain.Entities;

namespace AssetHub.Application.Abstractions;

//Append and read. There is no "update" or "delete" because the audit trail is append-only.
public interface IAuditRepository
{
    Task InsertAsync(AuditLogEntry entry, CancellationToken cancellationToken = default);
}
