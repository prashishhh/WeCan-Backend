using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WeCan.Infrastructure.Features.Registration.Delivery;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class MetaWhatsAppCodeSenderTests
{
    private const string Phone = "+9779841234567";
    private const string Code = "042917";
    private const string Token = "EAAG_synthetic_token";

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Received { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Received.Add((request, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return await respond(request, cancellationToken);
        }
    }

    private sealed class Logs : ILogger<MetaWhatsAppCodeSender>
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Enqueue(formatter(state, exception) + exception);
    }

    private static (MetaWhatsAppCodeSender Sender, Handler Handler, Logs Logs) Create(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond, TimeSpan? timeout = null)
    {
        var handler = new Handler(respond);
        var logs = new Logs();
        var options = new WhatsAppOptions(Token, "106540352242922", "wecan_verification_code", null, null);
        return (new MetaWhatsAppCodeSender(new HttpClient(handler), options, logs, timeout), handler, logs);
    }

    [Fact]
    public async Task AcceptedMessageIsDeliveredAsTheAuthenticationTemplateAsync()
    {
        var (sender, handler, logs) = Create((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"messages\":[{\"id\":\"wamid.x\",\"message_status\":\"accepted\"}]}")
        }));
        Assert.True(await sender.SendVerificationCodeAsync(Phone, Code, CancellationToken.None));

        var (request, body) = Assert.Single(handler.Received);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(new Uri("https://graph.facebook.com/v26.0/106540352242922/messages"), request.RequestUri);
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        Assert.Equal(Token, request.Headers.Authorization?.Parameter);

        var json = JsonNode.Parse(body)!;
        Assert.Equal("whatsapp", json["messaging_product"]!.GetValue<string>());
        Assert.Equal("individual", json["recipient_type"]!.GetValue<string>());
        Assert.Equal(Phone, json["to"]!.GetValue<string>());
        Assert.Equal("template", json["type"]!.GetValue<string>());
        var template = json["template"]!;
        Assert.Equal("wecan_verification_code", template["name"]!.GetValue<string>());
        Assert.Equal("en_US", template["language"]!["code"]!.GetValue<string>());

        var components = template["components"]!.AsArray();
        Assert.Equal(2, components.Count);
        var bodyComponent = components[0]!.AsObject();
        Assert.Equal("body", bodyComponent["type"]!.GetValue<string>());
        Assert.False(bodyComponent.ContainsKey("sub_type"));
        Assert.False(bodyComponent.ContainsKey("index"));
        AssertCodeParameter(bodyComponent);
        var button = components[1]!.AsObject();
        Assert.Equal("button", button["type"]!.GetValue<string>());
        Assert.Equal("url", button["sub_type"]!.GetValue<string>());
        Assert.Equal("0", button["index"]!.GetValue<string>());
        AssertCodeParameter(button);
        Assert.Empty(logs.Lines);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task RejectedMessageIsUnavailableAsync(HttpStatusCode status)
    {
        // Meta's error bodies can repeat the recipient, so the body must never reach a log.
        var (sender, handler, logs) = Create((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent($"{{\"error\":{{\"message\":\"{Phone} {Code} {Token}\"}}}}")
        }));
        Assert.False(await sender.SendVerificationCodeAsync(Phone, Code, CancellationToken.None));
        Assert.Single(handler.Received);
        AssertRedacted(Assert.Single(logs.Lines));
    }

    [Fact]
    public async Task UnreachableProviderIsUnavailableAsync()
    {
        var (sender, _, logs) = Create((_, _) => throw new HttpRequestException($"{Phone} {Code} {Token}"));
        Assert.False(await sender.SendVerificationCodeAsync(Phone, Code, CancellationToken.None));
        AssertRedacted(Assert.Single(logs.Lines));
    }

    [Fact]
    public async Task SlowProviderTimesOutWithoutRetryAsync()
    {
        var (sender, handler, logs) = Create(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }, TimeSpan.FromMilliseconds(50));
        Assert.False(await sender.SendVerificationCodeAsync(Phone, Code, CancellationToken.None));
        Assert.Single(handler.Received);
        AssertRedacted(Assert.Single(logs.Lines));
    }

    [Fact]
    public async Task CallerCancellationIsNotReportedAsFailureAsync()
    {
        var (sender, _, logs) = Create(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            sender.SendVerificationCodeAsync(Phone, Code, source.Token));
        Assert.Empty(logs.Lines);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345a")]
    [InlineData("J$FpnYnP")]
    public async Task OnlySixDigitCodesAreSentAsync(string code)
    {
        var (sender, handler, _) = Create((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            sender.SendVerificationCodeAsync(Phone, code, CancellationToken.None));
        Assert.Empty(handler.Received);
    }

    private static void AssertCodeParameter(JsonObject component)
    {
        var parameter = Assert.Single(component["parameters"]!.AsArray())!;
        Assert.Equal("text", parameter["type"]!.GetValue<string>());
        Assert.Equal(Code, parameter["text"]!.GetValue<string>());
    }

    private static void AssertRedacted(string line)
    {
        Assert.DoesNotContain(Phone, line, StringComparison.Ordinal);
        Assert.DoesNotContain("9841234567", line, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, line, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, line, StringComparison.Ordinal);
    }
}
