using AssetHub.Application.Abstractions;
using AssetHub.Contracts.Assets;
using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Persistence;
using Dapper;

namespace AssetHub.Infrastructure.Repositories;

internal class MaintenanceRepository : DapperRepositoryBase, IMaintenanceRepository
{
    private const string SelectProjection = """
        SELECT
            mr.Id,
            mr.AssetId,
            a.AssetTag,
            a.Name AS AssetName,
            mr.Type,
            mr.Status,
            mr.Title,
            mr.Description,
            mr.ScheduledForUtc,
            mr.StartedUtc,
            mr.CompletedUtc,
            pb.FullName AS PerformedByName,
            mr.Cost,
            mr.Vendor,
            mr.Resolution,
            mr.ResultingCondition
    """;

    private const string FromAndJoins = """
        FROM dbo.MaintenanceRecords mr
        INNER JOIN dbo.Assets a ON mr.AssetId = a.Id
        LEFT JOIN dbo.Users pb ON mr.PerformedByUserId = pb.Id
    """;

    private const string OpenStatuses = "(1, 2)"; // Scheduled, InProgress

    public MaintenanceRepository(DbSession session) : base(session)
    {
    }

    public async Task<int> InsertAsync(MaintenanceRecord record, CancellationToken cancellationToken = default)
    {
        var sql = """
            INSERT INTO MaintenanceRecords (AssetId, Type, Status, Title, Description, ScheduledForUtc, Vendor, CreatedUtc, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@AssetId, @Type, @Status, @Title, @Description, @ScheduledForUtc, @Vendor, @CreatedUtc, @CreatedBy);
        """;

        var connection = await ConnectionAsync(cancellationToken);
        var id = await connection.ExecuteScalarAsync<int>(await CommandAsync(sql, record, cancellationToken));
        record.Id = id;
        return id;
    }

    public async Task<IReadOnlyList<MaintenanceSummaryDto>> GetUpcomingAsync(int take, CancellationToken cancellationToken = default)
    {
        var sql = $"""
           {SelectProjection.Replace("SELECT", "SELECT TOP (@Take)")}
           {FromAndJoins}
           WHERE mr.Status IN {OpenStatuses}
           ORDER BY mr.ScheduledForUtc ASC, mr.Id ASC
        """;

        var connection = await ConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<MaintenanceSummaryDto>(await CommandAsync(sql, new { Take = take }, cancellationToken));

        return rows.ToList();
    }
}
