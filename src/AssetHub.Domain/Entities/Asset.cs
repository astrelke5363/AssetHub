using AssetHub.Domain.Enums;
using AssetHub.Domain.Exceptions;

namespace AssetHub.Domain.Entities;

// An individual piece of tracked equipment.
public class Asset
{
    public int Id { get; set; }

    public string AssetTag { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? SerialNumber { get; set; }

    public string? Model { get; set; }

    public int CategoryId { get; set; }

    public int LocationId { get; set; }

    public int? ManufacturerId { get; set; }

    public AssetStatus Status { get; set; } = AssetStatus.Available;

    public AssetCondition Condition { get; set; } = AssetCondition.Good;

    public DateOnly? PurchaseDate { get; set; }

    public decimal? PurchaseCost { get; set; }

    public DateOnly? WarrantyExpiresOn { get; set; }

    public string? Notes { get; set; }

    public DateOnly? DisposedOn { get; set; }

    public string? DisposalReason { get; set; }

    public DateTime CreatedUtc { get; set; }

    public string CreatedBy { get; set; } = string.Empty;

    public DateTime? UpdatedUtc { get; set; }

    public string? UpdatedBy { get; set; }

    public byte[]? RowVersion { get; set; }

    public bool IsDisposed => Status == AssetStatus.Disposed;


    public void MarkAssigned()
    {
        GuardNotDisposed();

        if (Status != AssetStatus.Available)
        {
            throw new BusinessRuleViolationException(
                "asset.assign.not_available",
                $"Asset '{AssetTag}' cannot be checked out because its status is {Status}. Only Available assets can be checked out.");
        }

        Status = AssetStatus.Assigned;
    }

    private void GuardNotDisposed()
    {
        if (IsDisposed)
        {
            throw new BusinessRuleViolationException(
                "asset.transition.disposed",
                $"Asset '{AssetTag}' is disposed. Disposed assets accepts no further state changes.");
        }
    }
}
