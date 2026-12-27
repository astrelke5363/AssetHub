namespace AssetHub.Domain.Enums;

public enum MaintenanceStatus : byte
{
    Scheduled = 1,
    InProgress = 2,
    Completed = 3,
    Canceled = 4,
}
