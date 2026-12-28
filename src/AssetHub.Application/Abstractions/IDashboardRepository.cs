using AssetHub.Contracts.Dashboard;

namespace AssetHub.Application.Abstractions;

public interface IDashboardRepository
{
    /*
     * Counts, totals and breakdowns in a single command with several result sets. The 
     * upcoming-maintenance and recent-assignment lists are filled in by their own
     * repositories, since those queries are already written and tested there.
     */
    Task<DashboardSummaryDto> GetSummaryAsync(DateTime nowUtc, CancellationToken cancellationToken = default);
}
