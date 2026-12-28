using AssetHub.Domain.Entities;

namespace AssetHub.Application.Abstractions;

//Persistence for the asset aggregate.
public interface IAssetRepository
{
    Task<Asset?> GetByTagAsync(string assetTag, CancellationToken cancellationToken = default);

    Task<int> InsertAsync(Asset asset, CancellationToken cancellationToken = default);

    // Status-only update, used by the assignment and maintenance flows.
    Task UpdateStatusAsync(int assetId, Asset asset, CancellationToken cancenllationToken = default);
}
