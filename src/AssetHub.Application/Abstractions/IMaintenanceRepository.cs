using AssetHub.Contracts.Assets;
using AssetHub.Domain.Entities;

namespace AssetHub.Application.Abstractions;

public interface IMaintenanceRepository
{
    Task<int> InsertAsync(MaintenanceRecord record, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MaintenanceSummaryDto>> GetUpcomingAsync(int take, CancellationToken cancellationToken = default);
}
