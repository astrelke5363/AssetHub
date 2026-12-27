namespace AssetHub.Domain.Entities;

// Common shape for the three reference-data tables.
public abstract class LookupEntity
{
    public int Id { get; set; }

    public String Name { get; set; } = string.Empty;

    /*
     * Lookups are deactivated rather than deleted once they have been used, so 
     * historical assets keep a resolvable category/location/manufacturer.
     */
    public bool IsActive { get; set; } = true;

    public DateTime CreatedUtc { get; set; }

    public DateTime? UpdatedUtc { get; set; }
}

// Classifiaction of an asset -- "Laptop", "Microscope", "Vehicle".
public class Category : LookupEntity
{
    public string? Description { get; set; }

    // Drives the default warranty/refresh horizon suggested in the UI.
    public int? DefaultUsefulLifeMonths { get; set; }
}

// Where an asset physically lives.
public class Location : LookupEntity
{
    public string? Building { get; set; }

    public string? Floor { get; set; }

    public string? Room { get; set; }

    public string FullAddress
    {
        get
        {
            return string.Join(" / ", new[] { Building, Floor, Room }.Where(p => !string.IsNullOrWhiteSpace(p)));
        }
    }
}

// Who made the equipment, plus the support contact used when raising repairs. 
public class Manufacturer : LookupEntity
{
    public string? SupportPhone { get; set; }

    public string? SupportEmail { get; set; }

    public string? WebsiteUrl { get; set; }
}
