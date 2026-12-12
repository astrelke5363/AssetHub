namespace AssetHub.Domain.Enums;

//The kind of change recorded on the immutable audit trail
public enum AuditAction : byte
{
    Create = 1,
    Update = 2,
    Delete = 3,
    StatusChanged = 4,
    Assigned = 5,
    Returned = 6,
    Disposed = 7,
    MaintenanceScheduled = 8,
    MaintenanceStarted = 9,
    MaintenanceCompleted = 10,
    MaintenanceCancelled = 11,
    LoggedIn = 12
}
