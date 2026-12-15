using Microsoft.Extensions.Logging;

namespace TooGoodToGo.Identity.Sms;

/// <summary>
/// Stand-in for Nikita on test servers: sends nothing, and every code is the fixed Sms:MockCode
/// (wired in DependencyInjection), so testers and app developers can log in with any phone.
/// Refused in Production.
/// </summary>
public sealed class MockSmsSender(ILogger<MockSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string phoneE164, string text, CancellationToken ct = default)
    {
        logger.LogInformation("SMS to {Phone} not sent (mock provider, code is fixed)", phoneE164);
        return Task.CompletedTask;
    }
}
