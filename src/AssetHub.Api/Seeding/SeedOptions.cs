namespace AssetHub.Api.Seeding;

//Controls what DataSeeder creates on startup.
public sealed class SeedOptions
{
    public const string SectionName = "Seeding";

    /*
     * Whether to seed at all. On in development; a production deployment turns this off
     * once the first administrator exists.
     */
    public bool Enabled { get; set; } = true;

    public string AdminEmail { get; set; } = "admin@assethub.local";

    /*
     * Never given a default. Supply it through user secrets locally, or a secret store in a 
     * deployed environment -- default here would become the password on every install.
     */
    public string AdminPassword { get; set; } = string.Empty;

    //Whether to create the sample users, assets, assignments and work orders.
    public bool DemoData { get; set; }

    //Shared password for the demo accounts. Only meaningful when DemoData is on.
    public string DemoUserPassword { get; set; } = string.Empty;
}
