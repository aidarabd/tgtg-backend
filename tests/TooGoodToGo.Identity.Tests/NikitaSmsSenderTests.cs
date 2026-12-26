using System.Net;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TooGoodToGo.Identity.Configuration;
using TooGoodToGo.Identity.Sms;

namespace TooGoodToGo.Identity.Tests;

/// <summary>NikitaSmsSender against canned responses in the format smspro.nikita.kg actually returns.</summary>
public sealed class NikitaSmsSenderTests
{
    private const string Ns = "http://Giper.mobi/schema/Message";

    private static string Response(string status, string message = "") =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><response xmlns="{Ns}"><id>ABC</id><status>{status}</status><phones>1</phones><smscnt>1</smscnt><message>{message}</message></response>""";

    private static (NikitaSmsSender Sender, StubHandler Handler) Create(string body, bool test = false,
        HttpStatusCode code = HttpStatusCode.OK)
    {
        var handler = new StubHandler(body, code);
        var options = Options.Create(new SmsOptions
        {
            Provider = "Nikita",
            Nikita = new NikitaOptions { Login = "login", Password = "pwd", Sender = "SMSPRO.KG", Test = test },
        });
        return (new NikitaSmsSender(new HttpClient(handler), options, NullLogger<NikitaSmsSender>.Instance), handler);
    }

    [Fact]
    public async Task Status0_WithNamespace_IsSuccess()
    {
        var (sender, handler) = Create(Response("0"));

        await sender.SendAsync("+996555123456", "Ваш код: 123456");

        var sent = XDocument.Parse(handler.RequestBody!).Root!;
        Assert.Equal("996555123456", sent.Element("phones")!.Element("phone")!.Value);
        Assert.Equal("SMSPRO.KG", sent.Element("sender")!.Value);
        Assert.Equal("Ваш код: 123456", sent.Element("text")!.Value);
        Assert.Null(sent.Element("test"));
    }

    [Fact]
    public async Task Status11_InTestMode_IsSuccess()
    {
        var (sender, handler) = Create(Response("11"), test: true);

        await sender.SendAsync("+996555123456", "Ваш код: 123456");

        Assert.Equal("1", XDocument.Parse(handler.RequestBody!).Root!.Element("test")!.Value);
    }

    [Fact]
    public async Task Status11_OutsideTestMode_Fails()
    {
        var (sender, _) = Create(Response("11"));

        await Assert.ThrowsAsync<SmsSendException>(() => sender.SendAsync("+996555123456", "x"));
    }

    [Theory]
    [InlineData("2")] // invalid authorization
    [InlineData("4")] // insufficient funds
    [InlineData("5")] // invalid sender name
    public async Task ErrorStatus_Fails(string status)
    {
        var (sender, _) = Create(Response(status, "error text"));

        var ex = await Assert.ThrowsAsync<SmsSendException>(() => sender.SendAsync("+996555123456", "x"));
        Assert.Contains(status, ex.Message);
    }

    [Fact]
    public async Task UnparseableBody_Fails()
    {
        var (sender, _) = Create("not xml");

        await Assert.ThrowsAsync<SmsSendException>(() => sender.SendAsync("+996555123456", "x"));
    }

    [Fact]
    public async Task HttpError_Fails()
    {
        var (sender, _) = Create("", code: HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<SmsSendException>(() => sender.SendAsync("+996555123456", "x"));
    }

    private sealed class StubHandler(string body, HttpStatusCode code) : HttpMessageHandler
    {
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(code) { Content = new StringContent(body) };
        }
    }
}
