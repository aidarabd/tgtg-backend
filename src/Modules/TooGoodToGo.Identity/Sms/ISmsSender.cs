namespace TooGoodToGo.Identity.Sms;

public interface ISmsSender
{
    /// <param name="phoneE164">Phone in E.164 format, e.g. +996555123456.</param>
    Task SendAsync(string phoneE164, string text, CancellationToken ct = default);
}
