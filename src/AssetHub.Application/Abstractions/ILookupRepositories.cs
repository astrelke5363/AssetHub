using AssetHub.Contracts.Lookups;
using AssetHub.Domain.Entities;

namespace AssetHub.Application.Abstractions;

/*
 * Shared surface for the three reference-data tables. Generic because the operations
 * really are identical - the alternative was three near-copies of the same interface.
 */
public interface ILookupRepository<TEntity, TDto>
    where TEntity : LookupEntity
{
    Task<IReadOnlyList<LookupOptionDto>> GetOptionsAsync(CancellationToken cancellationToken = default);
}

public interface ICategoryRepository : ILookupRepository<Category, CategoryDto>;

public interface ILocationRepository : ILookupRepository<Location, LocationDto>;

public interface IManufacturerRepository : ILookupRepository<Manufacturer, ManufacturerDto>;
