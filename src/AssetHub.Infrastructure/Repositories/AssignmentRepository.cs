using AssetHub.Application.Abstractions;
using AssetHub.Contracts.Assets;
using AssetHub.Contracts.Common;
using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Persistence;
using Dapper;


namespace AssetHub.Infrastructure.Repositories;

internal sealed class AssignmentRepository : DapperRepositoryBase, IAssignmentRepository
{
    private static readonly Dictionary<string, string> SortableColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        [nameof(AssignmentDto.AssignedOnUtc)] = "asg.AssignedOnUtc",
        [nameof(AssignmentDto.DueBackOnUtc)] = "asg.DueBackOnUtc",
        [nameof(AssignmentDto.ReturnedOnUtc)] = "asg.ReturnedOnUtc",
        [nameof(AssignmentDto.AssetTag)] = "a.AssetTag",
        [nameof(AssignmentDto.AssignedToName)] = "u.FullName"
    };

    private const string SelectProjection = """
        SELECT
            asg.Id,
            asg.AssetId,
            a.AssetTag,
            a.Name AS AssetName,
            asg.AssignedToUserId,
            u.FullName AS AssignedToName,
            u.Department AS AssignedToDepartment,
            asg.AssignedOnUtc,
            asg.DueBackOnUtc,
            asg.ReturnedOnUtc,
            asg.ReturnedCondition,
            co.FullName AS CheckedOutByName,
            ci.FullName AS CheckedInByName,
            asg.Notes
    """;

    private const string FromAndJoins = """
        FROM AssetAssignments asg
        INNER JOIN Assets a ON asg.AssetId = a.Id
        INNER JOIN Users u ON asg.AssignedToUserId = u.Id
        INNER JOIN Users co ON asg.CheckedOutByUserId = co.Id
        LEFT JOIN Users ci ON asg.CheckedInByUserId = ci.Id
    """;

    public AssignmentRepository(DbSession session) : base(session)
    {
    }

    public async Task<PagedResult<AssignmentDto>> SearchAsync(AssignmentQuery query, CancellationToken cancellationToken = default)
    {
        var cluases = new List<string>();
        var parameters = new DynamicParameters();

        if (query.AssetId is { } assetId)
        {
            cluases.Add("asg.AssetId = @AssetId");
            parameters.Add("AssetId", assetId);
        }

        if (query.AssignedToUserId is { } userId)
        {
            cluases.Add("asg.AssignedToUserId = @AssignedToUserId");
            parameters.Add("AssignedToUserId", userId);
        }

        if (query.OpenOnly is { } openOnly)
        {
            cluases.Add(openOnly ? "asg.ReturnedOnUtc IS NULL" : "asg.ReturnedOnUtc >= asg.AssignedOnUtc");
        }

        if (query.OverdueOnly)
        {
            cluases.Add("(asg.ReturnedOnUtc IS NULL AND asg.DueBackOnUtc IS NOT NULL AND asg.DueBackOnUtc < SYSUTCDATETIME())");
        }

        var where = cluases.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", cluases);
        var sortColumn = ResolveSortColumn(query.SortBy, SortableColumns, "asg.AssignedOnUtc");
        var direction = SortDirection(query.SortDescending);

        parameters.Add("Offset", query.Offset);
        parameters.Add("PageSize", query.PageSize);

        var sql = $"""
            {SelectProjection}
            {FromAndJoins}
            {where}
            ORDER BY {sortColumn} {direction}, asg.Id DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

            SELECT COUNT(1)
            {FromAndJoins}
            {where};
        """;

        var connection = await ConnectionAsync(cancellationToken);
        var command = new CommandDefinition(sql, parameters, Session.Transaction, cancellationToken: cancellationToken);

        await using var multi = await connection.QueryMultipleAsync(command);
        var items = (await multi.ReadAsync<AssignmentDto>()).ToList();
        var total = await multi.ReadSingleAsync<int>();

        return PagedResult<AssignmentDto>.Create(items, query.Page, query.PageSize, total);
    }

    public async Task<int> InsertAsync(AssetAssignment assignment, CancellationToken cancellationToken = default)
    {
        var sql = """
            INSERT INTO dbo.AssetAssignments
            (AssetId, AssignedToUserId, AssignedOnUtc, DueBackOnUtc, CheckedOutByUserId, Notes)
            OUTPUT INSERTED.Id
            VALUES
            (@AssetId, @AssignedToUserId, @AssignedOnUtc, @DueBackOnUtc, @CheckedOutByUserId, @Notes);
        """;

        var connection = await ConnectionAsync(cancellationToken);
        var id = await connection.ExecuteScalarAsync<int>(await CommandAsync(sql, new
        {
            assignment.AssetId,
            assignment.AssignedToUserId,
            assignment.AssignedOnUtc,
            assignment.DueBackOnUtc,
            assignment.CheckedOutByUserId,
            assignment.Notes
        }, cancellationToken));
        assignment.Id = id;
        return id;
    }
}
