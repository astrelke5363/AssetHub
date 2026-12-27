using AssetHub.Domain.Enums;

namespace AssetHub.Domain.Entities;

public class MaintenanceRecord
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public MaintenanceType Type { get; set; }

    public MaintenanceStatus Status { get; set; } = MaintenanceStatus.Scheduled;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTime? ScheduledForUtc { get; set; }

    public DateTime? StartedUtc { get; set; }

    public DateTime? CompletedUtc { get; set; }

    public Guid? PerformedByUserId { get; set; }

    public decimal? Cost { get; set; }

    public string? Vendor { get; set; }

    public string? Resolution { get; set; }

    public AssetCondition? ResultingCondition { get; set; }

    public DateTime CreatedUtc { get; set; }

    public string CreatedBy { get; set; } = string.Empty;

    public DateTime? UpdatedUtc { get; set; }

    public string? UpdatedBy { get; set; }
}
