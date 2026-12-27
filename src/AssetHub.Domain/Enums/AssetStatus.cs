namespace AssetHub.Domain.Enums;

// Lifecycle state of an asset. Persisted as TINYINT, so values are explicit and never renumbered.
public enum AssetStatus : byte
{
    // In stock and free to be checked out.
    Available = 1,

    // Currently checked out to a person.
    Assigned = 2,

    // Out of service while maintenance is scheduled or in progress. 
    UnderMaintenance = 3,

    // Reported missing; retained for audit but no usable.
    Lost = 4,

    // Retired permanently. Terminal state -- no further transitions are allowed.
    Disposed = 5
}
