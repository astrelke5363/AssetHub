using AssetHub.Contracts.Common;
using AssetHub.Domain.Enums;

namespace AssetHub.Contracts.Assets;

public sealed record AssignmentDtos
{
    public int Id { get; init; }
    public int AssetId { get; init; }
    public string AssetTag { get; init; } = string.Empty;
    public string AssetName { get; init; } = string.Empty;

    public Guid AssignedToUserId { get; init; }
    public string AssignedToName { get; init; } = string.Empty;
    public string? AssignedToDepartment { get; init; }

    public DateTime AssignedOnUtc { get; init; }
    public DateTime? DueBackOnUtc { get; init; }
    public DateTime? ReturnedOnUtc { get; init; }
    public AssetCondition? ReturnedCondition { get; init; }

    public string CheckedOutByName { get; init; } = string.Empty;
    public string? CheckedInByName {  get; init; }
    public string? Notes {  get; init; }

    public bool IsOpen => ReturnedOnUtc is null;
}

// Filters for the assignment list -- used for the "who has what" and overdue views
public sealed record AssignmentQuery : PagedQuery
{
    public int? AssetId { get; init; }
    public Guid? AssignedToUserId { get; init; }

    public bool? OpenOnly { get; init; }

    public bool OverdueOnly { get; init; }
}
