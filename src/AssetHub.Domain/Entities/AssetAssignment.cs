using AssetHub.Domain.Enums;

namespace AssetHub.Domain.Entities;

/*
 * One check-out of an asset to a person. Rows are never updated except to close them out,
 * so the table doubles as the custody history for an asset.
 */
public class AssetAssignment
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    // The person holding the asset.
    public Guid AssignedToUserId { get; set; }

    public DateTime AssignedOnUtc { get; set; }

    // Optional expected return date; drives the "overdue" view on the dashboard.
    public DateTime? DueBackOnUtc { get; set; }

    public DateTime? ReturnedOnUtc { get; set; }

    public AssetCondition? ReturnedCondition { get; set; }

    public Guid CheckedOutByUserId { get; set; }

    public Guid? CheckedInByUserId { get; set; }

    public string? Notes { get; set; }

    // An assignment is open until the asset comes back.
    public bool IsOpen => ReturnedOnUtc is null;

    public bool IsOverdue(DateTime asOfUtc) =>
        IsOpen && DueBackOnUtc is not null && DueBackOnUtc < asOfUtc;
}
