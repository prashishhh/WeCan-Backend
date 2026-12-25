using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Notifications.PhoneAlerts.Firebase;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>What Google receives, and what its answers mean. No test reaches Google.</summary>
public sealed class FirebaseAlertSenderTests
{
    private const string Phone = "dK3pQ9synthetic_phone";
    private const string AccessToken = "synthetic-access";
    private const string Account = "alerts@wecan-test.iam.gserviceaccount.com";
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Chat = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Notification = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RSA Key = RSA.Create(2048);

    private static readonly AlertMessage Alert = new(Phone,
        AlertTexts.For(NotificationKind.MessageReceived, AlertLanguage.Nepali), "messages", "message_received", Chat,
        Notification, Now.AddHours(24));

    private sealed class Google : HttpMessageHandler
    {
        public ConcurrentQueue<string> TokenForms { get; } = new();
        public ConcurrentQueue<(Uri Address, AuthenticationHeaderValue? By, string Body)> Alerts { get; } = new();

        public Func<HttpResponseMessage> Tokens { get; set; } = () =>
            Json(HttpStatusCode.OK, $$"""{"access_token":"{{AccessToken}}","expires_in":3599,"token_type":"Bearer"}""");

        public Func<HttpResponseMessage> Answers { get; set; } = () =>
            Json(HttpStatusCode.OK, """{"name":"projects/wecan-test/messages/1"}""");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (request.RequestUri == GoogleAccessTokens.Endpoint)
            {
                TokenForms.Enqueue(body);
                return Tokens();
            }

            Alerts.Enqueue((request.RequestUri!, request.Headers.Authorization, body));
            return Answers();
        }
    }

    private sealed class Logs : ILogger<FirebaseAlertSender>, ILogger<GoogleAccessTokens>
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Enqueue(formatter(state, exception) + exception);
    }

    private sealed class Service : IDisposable
    {
        private readonly GoogleAccessTokens tokens;
        private readonly HttpClient client;

        public Service(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
        {
            client = new HttpClient(handler ?? Google);
            var settings = new FirebaseSettings("wecan-test", Account, new RsaSecurityKey(Key) { KeyId = "key-1" });
            tokens = new GoogleAccessTokens(client, settings, Clock, Logs);
            Sender = new FirebaseAlertSender(client, settings, tokens, Clock, Logs, timeout);
        }

        public Google Google { get; } = new();
        public Logs Logs { get; } = new();
        public RegistrationApi.ManualClock Clock { get; } = new(Now);
        public FirebaseAlertSender Sender { get; }

        public Task<AlertDelivery> SendAsync() => Sender.SendAsync(Alert, CancellationToken.None);

        public void Dispose()
        {
            tokens.Dispose();
            client.Dispose();
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    private static string Error(string code) => $$"""
        {"error":{"message":"{{Phone}}","details":[
            {"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"{{code}}"}]} }
        """;

    [Fact]
    public async Task AnAlertGoesToBothKindsOfPhonesAsync()
    {
        using var service = new Service();
        Assert.Equal(AlertOutcome.Sent, (await service.SendAsync()).Outcome);
        var (address, by, body) = Assert.Single(service.Google.Alerts);
        Assert.Equal("https://fcm.googleapis.com/v1/projects/wecan-test/messages:send", address.AbsoluteUri);
        Assert.Equal("Bearer " + AccessToken, by!.ToString());
        var expected = JsonNode.Parse($$"""
            {"message":{
              "fid":"{{Phone}}",
              "notification":{"title":"{{Alert.Text.Title}}","body":"{{Alert.Text.Body}}"},
              "data":{"type":"message_received","subjectId":"{{Chat}}","notificationId":"{{Notification}}"},
              "android":{"priority":"HIGH","ttl":"86400s",
                "notification":{"channel_id":"messages","tag":"message_received:{{Chat:N}}"} },
              "apns":{
                "headers":{"apns-push-type":"alert","apns-priority":"10",
                  "apns-collapse-id":"message_received:{{Chat:N}}",
                  "apns-expiration":"{{Alert.ExpiresAt.ToUnixTimeSeconds()}}"},
                "payload":{"aps":{"sound":"default","thread-id":"messages"} } } } }
            """)!;
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(body)), body);
        Assert.Empty(service.Logs.Lines);
    }

    [Fact]
    public void AnAlertAboutSeveralThingsNamesNone()
    {
        var message = JsonSerializer.SerializeToNode(FirebaseMessage.From(Alert with
        {
            Type = AlertRules.SummaryCode,
            SubjectId = null,
            NotificationId = null
        }, Now))!["message"]!;
        Assert.Equal($$"""{"type":"{{AlertRules.SummaryCode}}"}""", message["data"]!.ToJsonString());
        Assert.Equal(AlertRules.SummaryCode, message["android"]!["notification"]!["tag"]!.GetValue<string>());
    }

    [Fact]
    public void EveryAlertFitsTheLimitsOfApple()
    {
        foreach (var kind in Enum.GetValues<NotificationKind>().Where(kind => AlertRules.Group(kind) is not null))
        {
            var message = FirebaseMessage.From(Alert with { Type = NotificationRules.Code(kind) }, Now).Message;
            Assert.InRange(message.Apns.Headers.CollapseId.Length, 1, 64);
            Assert.InRange(JsonSerializer.SerializeToUtf8Bytes(message).Length, 1, 4096);
        }
    }

    [Fact]
    public async Task TheServiceAccountProvesItselfOnceForManyAlertsAsync()
    {
        using var service = new Service();
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => service.SendAsync()));
        var form = Assert.Single(service.Google.TokenForms).Split('&')
            .Select(part => part.Split('=')).ToDictionary(part => part[0], part => Uri.UnescapeDataString(part[1]));
        Assert.Equal("urn:ietf:params:oauth:grant-type:jwt-bearer", form["grant_type"]);
        var statement = await new JsonWebTokenHandler().ValidateTokenAsync(form["assertion"],
            new TokenValidationParameters
            {
                ValidIssuer = Account,
                ValidAudience = "https://oauth2.googleapis.com/token",
                IssuerSigningKey = new RsaSecurityKey(Key),
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                LifetimeValidator = (from, to, _, _) => from <= Now && to > Now && to <= Now.AddHours(1)
            });
        Assert.True(statement.IsValid, statement.Exception?.Message);
        Assert.Equal("https://www.googleapis.com/auth/firebase.messaging", statement.Claims["scope"]);
        Assert.Equal("key-1", ((JsonWebToken)statement.SecurityToken).Kid);

        // The next one is asked for shortly before the first one ends.
        service.Clock.Advance(TimeSpan.FromMinutes(54));
        await service.SendAsync();
        Assert.Single(service.Google.TokenForms);
        service.Clock.Advance(TimeSpan.FromMinutes(1));
        await service.SendAsync();
        Assert.Equal(2, service.Google.TokenForms.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "UNREGISTERED", AlertOutcome.PhoneGone)]
    [InlineData(HttpStatusCode.NotFound, "OTHER", AlertOutcome.Unavailable)]
    [InlineData(HttpStatusCode.BadRequest, "INVALID_ARGUMENT", AlertOutcome.Refused)]
    [InlineData(HttpStatusCode.Unauthorized, "THIRD_PARTY_AUTH_ERROR", AlertOutcome.Unavailable)]
    [InlineData(HttpStatusCode.Forbidden, "SENDER_ID_MISMATCH", AlertOutcome.Unavailable)]
    [InlineData(HttpStatusCode.TooManyRequests, "QUOTA_EXCEEDED", AlertOutcome.Unavailable)]
    [InlineData(HttpStatusCode.InternalServerError, "INTERNAL", AlertOutcome.Unavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", AlertOutcome.Unavailable)]
    public async Task EachRefusalHasItsMeaningAsync(HttpStatusCode status, string code, AlertOutcome outcome)
    {
        using var service = new Service();
        service.Google.Answers = () => Json(status, Error(code));
        Assert.Equal(outcome, (await service.SendAsync()).Outcome);
        AssertRedacted(service.Logs);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("[]")]
    [InlineData("{\"error\":\"UNREGISTERED\"}")]
    [InlineData("{\"error\":{\"details\":[1,{\"errorCode\":5}]}}")]
    public async Task AnUnclear404ForgetsNoPhoneAsync(string body)
    {
        using var service = new Service();
        service.Google.Answers = () => Json(HttpStatusCode.NotFound, body);
        Assert.Equal(AlertOutcome.Unavailable, (await service.SendAsync()).Outcome);
    }

    [Fact]
    public async Task ThePauseThatGoogleAsksForIsPassedOnAsync()
    {
        using var service = new Service();
        service.Google.Answers = () =>
        {
            var answer = Json(HttpStatusCode.TooManyRequests, Error("QUOTA_EXCEEDED"));
            answer.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(90));
            return answer;
        };
        Assert.Equal(TimeSpan.FromSeconds(90), (await service.SendAsync()).RetryAfter);
        service.Google.Answers = () =>
        {
            var answer = Json(HttpStatusCode.ServiceUnavailable, "");
            answer.Headers.RetryAfter = new RetryConditionHeaderValue(Now.AddMinutes(5));
            return answer;
        };
        Assert.Equal(TimeSpan.FromMinutes(5), (await service.SendAsync()).RetryAfter);
    }

    [Fact]
    public async Task ARefusedTokenIsAskedForAgainAsync()
    {
        using var service = new Service();
        service.Google.Answers = () => Json(HttpStatusCode.Unauthorized, Error("UNAUTHENTICATED"));
        await service.SendAsync();
        await service.SendAsync();
        Assert.Equal(2, service.Google.TokenForms.Count);
    }

    [Fact]
    public async Task WithoutATokenNothingIsSentAsync()
    {
        using var service = new Service();
        foreach (var answer in new[]
        {
            Json(HttpStatusCode.Unauthorized, $$"""{"error":"invalid_grant","error_description":"{{Account}}"}"""),
            Json(HttpStatusCode.OK, "<html>"),
            Json(HttpStatusCode.OK, "{}")
        })
        {
            service.Google.Tokens = () => answer;
            Assert.Equal(AlertOutcome.Unavailable, (await service.SendAsync()).Outcome);
        }

        Assert.Empty(service.Google.Alerts);
        Assert.Equal(3, service.Logs.Lines.Count);
        AssertRedacted(service.Logs);
    }

    private sealed class Broken(Func<CancellationToken, Task> fail) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await fail(cancellationToken);
            throw new HttpRequestException($"{Phone} {AccessToken}");
        }
    }

    [Fact]
    public async Task AnUnreachableOrSlowServiceIsNoErrorAsync()
    {
        using var unreachable = new Broken(_ => Task.CompletedTask);
        using var first = new Service(unreachable);
        Assert.Equal(AlertOutcome.Unavailable, (await first.SendAsync()).Outcome);
        AssertRedacted(first.Logs);

        using var slow = new Broken(token => Task.Delay(Timeout.Infinite, token));
        using var second = new Service(slow, TimeSpan.FromMilliseconds(50));
        Assert.Equal(AlertOutcome.Unavailable, (await second.SendAsync()).Outcome);
        AssertRedacted(second.Logs);

        using var third = new Service(slow);
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => third.Sender.SendAsync(Alert, source.Token));
        Assert.Empty(third.Logs.Lines);
    }

    private static void AssertRedacted(Logs logs)
    {
        foreach (var line in logs.Lines)
        {
            Assert.DoesNotContain(Phone, line, StringComparison.Ordinal);
            Assert.DoesNotContain(AccessToken, line, StringComparison.Ordinal);
            Assert.DoesNotContain(Account, line, StringComparison.Ordinal);
            Assert.DoesNotContain(Chat.ToString(), line, StringComparison.Ordinal);
        }
    }
}
