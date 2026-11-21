using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TooGoodToGo.Identity.Configuration;

namespace TooGoodToGo.Identity.Sms;

/// <summary>Sends SMS through Nikita SMS (smspro.nikita.kg) XML API.</summary>
public sealed class NikitaSmsSender(HttpClient http, IOptions<SmsOptions> options, ILogger<NikitaSmsSender> logger)
    : ISmsSender
{
    private readonly NikitaOptions _o = options.Value.Nikita;

    public async Task SendAsync(string phoneE164, string text, CancellationToken ct = default)
    {
        var xml = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement("message",
                new XElement("login", _o.Login),
                new XElement("pwd", _o.Password),
                new XElement("id", NewMessageId()),
                new XElement("sender", _o.Sender),
                new XElement("text", text),
                new XElement("phones", new XElement("phone", phoneE164.TrimStart('+'))),
                _o.Test ? new XElement("test", 1) : null));

        using var content = new StringContent(xml.Declaration + xml.ToString(), Encoding.UTF8, "application/xml");
        using var response = await http.PostAsync(_o.Endpoint, content, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
            throw new SmsSendException($"Nikita SMS HTTP {(int)response.StatusCode}");

        // Response: <response><status>0</status>...</response>; 0 = accepted.
        var status = ParseStatus(body);
        if (status != "0")
        {
            logger.LogError("Nikita SMS rejected the message, status {Status}", status);
            throw new SmsSendException($"Nikita SMS status {status}");
        }
    }

    private static string? ParseStatus(string body)
    {
        try { return XDocument.Parse(body).Root?.Element("status")?.Value.Trim(); }
        catch { return null; }
    }

    private static string NewMessageId() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(6)); // 12 chars
}

public sealed class SmsSendException(string message) : Exception(message);
