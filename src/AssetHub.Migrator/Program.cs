using System.Reflection;
using DbUp;
using DbUp.Engine;
using Microsoft.Data.SqlClient;

namespace AssetHub.Migrator;

/*
 * Applies the schema. Runs as its own container in compose and as a step in CI, so
 * migrating is never a side effect of an API starting up --two API replicas would otherwise race.
 */
public static class Program
{
    private const string DemoScriptMarker = ".Scripts.Demo.";

    public static async Task<int> Main(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__AsetHub")
            ?? args.FirstOrDefault(a => a.StartsWith("--connection=",
            StringComparison.OrdinalIgnoreCase))?["--connection=".Length..];

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.Error.WriteLine(
                "No connection string. Set ConnectionStrings__AssetHub or pass --connection=<value>.");
            return 1;
        }

        var includeDemoData =
            args.Contains("--demo-data", StringComparer.OrdinalIgnoreCase)
            || string.Equals(Environment.GetEnvironmentVariable("SEED_DEMO_DATA"),
            "true", StringComparison.OrdinalIgnoreCase);

        if (!await WaitForServerAsync(connectionString, TimeSpan.FromMinutes(2)))
        {
            Console.Error.WriteLine("SQL Server did not become available in time");
            return 2;
        }

        /*
         * Creates the database if it does not exist. The scripts themselves only ever create
         * objects inside it.
         */
        EnsureDatabase.For.SqlDatabase(connectionString);

        var upgrader = DeployChanges.To
            .SqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetExecutingAssembly(),
                name => name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)
                    && (includeDemoData || !name.Contains(DemoScriptMarker, StringComparison.OrdinalIgnoreCase)))
            /*
             * Per-script transaction: a failing script rolls back on its own, and the scripts
             * that already succeeded stay applied, so a rerun picks up where it left off
             */
            .WithTransactionPerScript()
            .LogToConsole()
            .Build();

        if (!upgrader.IsUpgradeRequired())
        {
            Console.WriteLine("Database is already up to date");
            return 0;
        }

        Console.WriteLine($"Applying {upgrader.GetScriptsToExecute().Count} script(s){(includeDemoData ? " including demo data" : "")}...");

        DatabaseUpgradeResult result = upgrader.PerformUpgrade();

        if (!result.Successful)
        {
            Console.Error.WriteLine($"Migration failed on '{result.ErrorScript?.Name}': {result.Error}");
            return 3;
        }

        Console.WriteLine("Migration complete.");
        return 0;
    }

    /*
     * In compose the migrator starts alongside SQL Server, which takes tens of seconds to initialize,
     * and DbUp starts immediately, fails to connected, and crashes before SQL Server is ready to 
     * accept connections. Polling beats a fixed sleep that is either too short or wasteful.
     */
    private static async Task<bool> WaitForServerAsync(string connectionString, TimeSpan timeout)
    {
        // Connect to master: the application database may not exist yet.
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = "master",
            ConnectTimeout = 5
        };

        var deadline = DateTime.UtcNow + timeout;
        var attempt = 0;

        while (DateTime.UtcNow < deadline)
        {
            attempt++;

            try
            {
                await using var connection = new SqlConnection(builder.ConnectionString);
                await connection.OpenAsync();
                Console.WriteLine($"SQL Server reachable after {attempt} attempt(s).");
                return true;
            }
            catch (SqlException ex)
            {
                Console.WriteLine($"Attempt {attempt}: SQL Server not ready yet (...");
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }

        return false;
    }
}
