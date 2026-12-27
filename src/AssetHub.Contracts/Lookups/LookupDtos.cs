namespace AssetHub.Contracts.Lookups;

// Minimal shape for populating select lists
public sealed record LookupOptionDto(int Id, string Name);

public sealed record CategoryDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int? DefaultUsefulLifeMonths { get; init; }
    public bool IsActive { get; init; }

    // How many assets reference this category -- the UI disables delete when non-zero 
    public int AssetCount { get; init; }
}

public sealed record LocationDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Building { get; init; }
    public string? Floor { get; init; }
    public string? Room { get; init; }
    public bool IsActive {  get; init; }
    public int AssetCount { get; init; }
}

public sealed record ManufacturerDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? SupportPhone { get; init; }
    public string? SupportEmail { get; init; }
    public string? WebsiteUrl { get; init; }
    public bool IsActive { get; init; }
    public int AssetCount { get; init; }
}
