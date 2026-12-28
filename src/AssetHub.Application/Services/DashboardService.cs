using AssetHub.Application.Abstractions;
using AssetHub.Contracts.Assets;
using AssetHub.Contracts.Dashboard;

namespace AssetHub.Application.Services;

public interface IDashboardService
{
    Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);
}

/*
 * Assembles the landing page. The aggregate counts come from one multi-result-set 
 * query; the two list panels reuse the repository queries that already back their own screens.
 */
public sealed class DashboardService : IDashboardService
{
    private const int UpcomingMaintenanceCount = 5;
    private const int RecentAssignmentCount = 5;

    private readonly IDashboardRepository _dashboard;
    private readonly IMaintenanceRepository _maintenance;
    private readonly IAssignmentRepository _assignments;
    private readonly IDateTimeProvider _clock;

    public DashboardService(
        IDashboardRepository dashboard,
        IMaintenanceRepository maintenance,
        IAssignmentRepository assignments,
        IDateTimeProvider clock)
    {
        _dashboard = dashboard;
        _maintenance = maintenance;
        _assignments = assignments;
        _clock = clock;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        var summary = await _dashboard.GetSummaryAsync(now, cancellationToken);
        var upcoming = await _maintenance.GetUpcomingAsync(UpcomingMaintenanceCount, cancellationToken);

        var recent = await _assignments.SearchAsync(
            new AssignmentQuery
            {
                Page = 1,
                PageSize = RecentAssignmentCount,
                SortBy = nameof(AssignmentDto.AssignedOnUtc),
                SortDescending = true
            },
            cancellationToken);

        return summary with
        {
            UpcomingMaintenance = upcoming,
            RecentAssignments = recent.Items
        };
    }
}
