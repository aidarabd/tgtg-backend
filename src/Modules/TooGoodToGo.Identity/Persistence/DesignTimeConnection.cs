using Microsoft.Extensions.Configuration;

namespace TooGoodToGo.Identity.Persistence;

/// <summary>
/// Connection string for `dotnet ef` (design time only): the API's ConnectionStrings:Default, read like the API reads it —
/// appsettings.json, then appsettings.{ASPNETCORE_ENVIRONMENT or Development}.json, then environment variables
/// (ConnectionStrings__Default overrides both). `--connection` on the command line still wins over all of them.
/// </summary>
public static class DesignTimeConnection
{
    private const string ApiFolder = "src/TooGoodToGo.Api";

    public static string Get()
    {
        var apiDir = FindApiDir()
            ?? throw new InvalidOperationException(
                $"dotnet ef: could not find {ApiFolder} above the current folder. Run the command from the backend folder.");

        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                  ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                  ?? "Development";

        var config = new ConfigurationBuilder()
            .SetBasePath(apiDir)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile($"appsettings.{env}.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        return config.GetConnectionString("Default")
               ?? throw new InvalidOperationException(
                   $"dotnet ef: ConnectionStrings:Default is not set in {apiDir}/appsettings*.json or ConnectionStrings__Default.");
    }

    /// <summary>Walks up from the current folder, then from the tool's own folder, to the one holding the API project.</summary>
    private static string? FindApiDir()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, ApiFolder);
                if (File.Exists(Path.Combine(candidate, "appsettings.json"))) return candidate;
            }
        }
        return null;
    }
}
