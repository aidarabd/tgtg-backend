using Microsoft.Extensions.Logging;

namespace TooGoodToGo.Identity.Sms;

/// <summary>Development sender: writes the message to the log instead of sending it.</summary>
public sealed class ConsoleSmsSender(ILogger<ConsoleSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string phoneE164, string text, CancellationToken ct = default)
    {
        logger.LogWarning("SMS (not sent, console provider) to {Phone}: {Text}", phoneE164, text);
        return Task.CompletedTask;
    }
}
