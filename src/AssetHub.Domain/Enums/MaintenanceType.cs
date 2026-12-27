namespace AssetHub.Domain.Enums;

public enum MaintenanceType : byte
{
    // Planned servicing on a schedule.
    Preventive = 1,

    // Unplanned repair after a fault.
    Corrective = 2,

    // Safety or complainance inspection.
    Inspection = 3,

    //Accuracy calibration for measuring equipment.
    Calibration = 4
}
