namespace AssetHub.Domain.Enums;

// Physical condition grade, captured on intake and again on every check-in.
public enum AssetCondition : byte
{
    New = 1,
    Good = 2,
    Fair = 3,
    Poor = 4,
    Unserviceable = 5
}
