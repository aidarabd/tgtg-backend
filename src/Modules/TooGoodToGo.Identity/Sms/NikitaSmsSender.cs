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

        // Response: <response xmlns="http://Giper.mobi/schema/Message"><status>0</status>...</response>.
        // 0 = accepted for sending; 11 = valid but not sent or charged because <test>1</test> was set.
        var (status, error) = ParseResponse(body);
        if (status == "0" || (_o.Test && status == "11")) return;

        logger.LogError("Nikita SMS rejected the message, status {Status}: {Error}", status, error);
        throw new SmsSendException($"Nikita SMS status {status}");
    }

    /// <summary>Reads status and the optional error text, ignoring the XML namespace Nikita puts on the response.</summary>
    private static (string? Status, string? Error) ParseResponse(string body)
    {
        try
        {
            var root = XDocument.Parse(body).Root;
            string? Get(string name) => root?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim();
            return (Get("status"), Get("message"));
        }
        catch (System.Xml.XmlException)
        {
            return (null, null);
        }
    }

    private static string NewMessageId() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(6)); // 12 chars
}

public sealed class SmsSendException(string message) : Exception(message);
