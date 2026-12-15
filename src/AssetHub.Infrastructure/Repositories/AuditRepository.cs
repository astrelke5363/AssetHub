using AssetHub.Application.Abstractions;
using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Persistence;
using Dapper;

namespace AssetHub.Infrastructure.Repositories;

internal sealed class AuditRepository : DapperRepositoryBase, IAuditRepository
{
    public AuditRepository(DbSession dbSession) : base(dbSession)
    {
    }

    public async Task InsertAsync(AuditLogEntry entry, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO dbo.AuditLog
            (EntityType, EntityId, Action, Summary, Changes, PerformedByUserId, PerformedByUserName, CorrelationId, OccurredUtc)
            VALUES (@EntityType, @EntityId, @Action, @Summary, @Changes, @PerformedByUserId, @PerformedByUserName, @CorrelationId, @OccurredUtc);
            """;

        var connection = await ConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(await CommandAsync(sql, entry, cancellationToken));
    }

}
