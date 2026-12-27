using AssetHub.Contracts.Assets;
using AssetHub.Domain.Enums;

namespace AssetHub.Contracts.Dashboard;

/*
 * Everything the landing page needs, assembled server-side in a single multi-result-set
 * round trip rather than a handful of chatty calls from the browser.
 */
public sealed record DashboardSummaryDto
{
    public int TotalAssets { get; init; }
    public int AvailableAssets { get; init; }
    public int AssignedAssets { get; init; }
    public int UnderMaintenanceAssets { get; init; }
    public int DisposedAssets { get; init; }

    public decimal TotalPurchaseValue { get; init; }

    //Assets whose warranty lapses within the next 30 days.
    public int WarrantyExpiringSoon { get; init; }

    public int OverdueAssignments { get; init; }
    public int OverdueMaintenance {  get; init; }

    public IReadOnlyList<StatusCountDto> ByStatus { get; init; } = [];
    public IReadOnlyList<CategoryCountDto> ByCategory { get; init; } = [];
    public IReadOnlyList<MaintenanceSummaryDto> UpcomingMaintenance { get; init; } = [];
    public IReadOnlyList<AssignmentDtos> RecentAssignments { get; init; } = [];
}

public sealed record StatusCountDto(AssetStatus Status, int Count);

public sealed record CategoryCountDto(int CategoryId, string CategoryName, int Count);
