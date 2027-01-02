using AssetHub.Application.Abstractions;
using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Persistence;
using Dapper;

namespace AssetHub.Infrastructure.Repositories;

internal sealed class AssetRepository : DapperRepositoryBase, IAssetRepository
{
    public AssetRepository(DbSession session) : base(session)
    {
    }

    public async Task<Asset?> GetByTagAsync(string assetTag, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT Id, AssetTag, Name, SerialNumber, Model, CategoryId, LocationId, ManufacturerId,
                Status, Condition, PurchaseDate, PurchaseCost, WarrantyExpiresOn, Notes,
                DisposedOn, DisposalReason, CreatedUtc, CreatedBy, UpdatedUtc, UpdatedBy
            FROM dbo.Assets
            WHERE AssetTag = @AssetTag;
            """;

        var connection = await ConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<Asset>(
            await CommandAsync(sql, new { AssetTag = assetTag }, cancellationToken));
    }

    public async Task<int> InsertAsync(Asset asset, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.Assets
                (AssetTag, Name, SerialNumber, Model, CategoryId, LocationId, ManufacturerId,
                Status, Condition, PurchaseDate, PurchaseCost, WarrantyExpiresOn, Notes,
                CreatedUtc, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES
                (@AssetTag, @Name, @SerialNumber, @Model, @CategoryId, @LocationId, @ManufacturerId,
                @Status, @Condition, @PurchaseDate, @PurchaseCost, @WarrantyExpiresOn, @Notes,
                @CreatedUtc, @CreatedBy);
            """;

        var connection = await ConnectionAsync(cancellationToken);
        var id = await connection.ExecuteScalarAsync<int>(await CommandAsync(sql, asset, cancellationToken));
        asset.Id = id;
        return id;
    }

    public async Task UpdateStatusAsync(int assetId, Asset asset, CancellationToken cancellationToken = default)
    {
        /*
         * Status transitions deliberately skip the ROWVERSION check. They are driven by
         * check-in/check-out and maintenance, which already hold their own locks
         * related rows; failing them on a concurrent description edit would be wrong.
         */
        const string sql = """
            UPDATE dbo.Assets
            SET Status = @Status,
                Condition = @Condition,
                DisposedOn = @DisposedOn,
                DisposalReason = @DisposalReason,
                UpdatedUtc = @UpdatedUtc,
                UpdatedBy = @UpdatedBy
            WHERE Id = @Id;
            """;

        var connection = await ConnectionAsync(cancellationToken);

        await connection.ExecuteAsync(await CommandAsync(sql, new
        {
            Id = assetId,
            asset.Status,
            asset.Condition,
            asset.DisposedOn,
            asset.DisposalReason,
            asset.UpdatedUtc,
            asset.UpdatedBy
        }, cancellationToken));
    }
}
