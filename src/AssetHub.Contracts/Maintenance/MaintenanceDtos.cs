using AssetHub.Domain.Enums;

namespace AssetHub.Contracts.Assets;

public sealed record MaintenanceSummaryDto
{
    public int Id { get; init; }
    public int AssetId { get; init; }
    public string AssetTag { get; init; } = string.Empty;
    public string AssetName {  get; init; } = string.Empty;

    public MaintenanceType Type { get; init; }
    public MaintenanceStatus Status { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Description { get; init; }

    public DateTime? ScheduledForUtc { get; init; }
    public DateTime? StartedUtc { get; init; }
    public DateTime? CompletedUtc { get; init; }

    public string? PerformedByName { get; init; }
    public decimal? Cost { get; init; }
    public string? VendorName { get; init; }
    public string? Resolution {  get; init; }
    public AssetCondition? ResultingCondition { get; init; }

    // Scheduled work whose date has passed without being started.
    public bool IsOverdue(DateTime nowUtc) =>
        Status == MaintenanceStatus.Scheduled &&
        ScheduledForUtc is not null && ScheduledForUtc < nowUtc;
}
