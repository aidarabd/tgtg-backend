using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TooGoodToGo.Identity.Domain;

namespace TooGoodToGo.Identity.Users;

/// <summary>
/// Nobody can sign up as Admin, so the first admins come from config:
/// Identity:AdminPhones = "+996555123456,+996700111222". They log in with the SMS code and role Admin.
/// Removing a phone from the list does not take the role away.
/// </summary>
public sealed class AdminSeeder(UserAccounts accounts, IConfiguration config, ILogger<AdminSeeder> logger)
{
    public const string Key = "Identity:AdminPhones";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        foreach (var phone in ParsePhones(config[Key]))
        {
            await accounts.EnsureWithRoleAsync(phone, UserRole.Admin, ct);
            logger.LogInformation("Admin role ensured for {Phone}", phone);
        }
    }

    /// <summary>Comma or semicolon separated phones; an invalid one stops the start-up.</summary>
    public static IReadOnlyList<string> ParsePhones(string? value)
    {
        var result = new List<string>();
        foreach (var raw in (value ?? "").Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!PhoneNumber.TryNormalize(raw, out var phone))
                throw new InvalidOperationException($"{Key}: \"{raw}\" is not a Kyrgyz mobile number.");
            result.Add(phone);
        }
        return result;
    }
}
