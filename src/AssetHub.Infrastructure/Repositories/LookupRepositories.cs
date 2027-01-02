using AssetHub.Application.Abstractions;
using AssetHub.Contracts.Lookups;
using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Persistence;
using Dapper;

namespace AssetHub.Infrastructure.Repositories;

/*
 * The three reference-data tables share a shape, so the SQL differs only in table and 
 * column names. Those are supplied by the concrete subclasses as constants -- never from 
 * user input, so interpolating them into the SQL is safe.
 */
internal abstract class LookupRepositoryBase<TEntity, TDto> : DapperRepositoryBase, ILookupRepository<TEntity, TDto>
    where TEntity : LookupEntity
{
    protected LookupRepositoryBase(DbSession session) : base(session)
    {
    }

    // Unqualified table name, e.g. "Categories".
    protected abstract string TableName { get; }

    public async Task<IReadOnlyList<LookupOptionDto>> GetOptionsAsync(CancellationToken cancellationToken = default)
    {
        // Select lists only ever offer active rows; historical assets keep their inactive one.
        var sql = $"SELECT Id, Name FROM dbo.{TableName} WHERE IsActive = 1 ORDER BY Name;";

        var connection = await ConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<LookupOptionDto>(await CommandAsync(sql, null, cancellationToken));
        return rows.AsList();
    }
}

internal sealed class CategoryRepository : LookupRepositoryBase<Category, CategoryDto>, ICategoryRepository
{
    public CategoryRepository(DbSession session) : base(session)
    {
    }

    protected override string TableName => "Categories";
}

internal sealed class LocationRepository : LookupRepositoryBase<Location, LocationDto>, ILocationRepository
{
    public LocationRepository(DbSession session) : base(session)
    {
    }

    protected override string TableName => "Locations";
}

internal sealed class ManufacturerRepository : LookupRepositoryBase<Manufacturer, ManufacturerDto>, IManufacturerRepository
{
    public ManufacturerRepository(DbSession session) : base(session)
    {
    }

    protected override string TableName => "Manufacturers";
}
