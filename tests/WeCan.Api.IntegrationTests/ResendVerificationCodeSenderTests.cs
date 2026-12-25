using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Registration.Delivery;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class ResendVerificationCodeSenderTests
{
    private const string Email = "person@example.invalid";
    private const string Code = "042917";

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

    private sealed class Logs : ILogger<ResendVerificationCodeSender>
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Enqueue(formatter(state, exception) + exception);
    }

    private static (ResendVerificationCodeSender Sender, Handler Handler, Logs Logs) Create(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond, TimeSpan? timeout = null)
    {
        var handler = new Handler(respond);
        var logs = new Logs();
        var sender = new ResendVerificationCodeSender(new HttpClient(handler),
            new ResendOptions("re_synthetic_key", "WeCan <sender@example.invalid>"), logs, timeout);
        return (sender, handler, logs);
    }

    [Fact]
    public async Task AcceptedEmailIsDeliveredAsync()
    {
        var (sender, handler, logs) = Create((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"x\"}") }));
        Assert.True(await sender.SendRegistrationCodeAsync(Email, Code, TimeSpan.FromMinutes(5), CancellationToken.None));

        var (request, body) = Assert.Single(handler.Received);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(new Uri("https://api.resend.com/emails"), request.RequestUri);
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        Assert.Equal("re_synthetic_key", request.Headers.Authorization?.Parameter);
        var json = JsonNode.Parse(body)!;
        Assert.Equal("WeCan <sender@example.invalid>", json["from"]!.GetValue<string>());
        Assert.Equal(Email, Assert.Single(json["to"]!.AsArray())!.GetValue<string>());
        Assert.DoesNotContain(Code, json["subject"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(Code, json["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("5 minutes", json["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(Code, json["html"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Empty(logs.Lines);
    }

    [Fact]
    public async Task AStaffInvitationHoldsTheLinkAndIsNeverLoggedAsync()
    {
        var (sender, handler, logs) = Create((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var link = new Uri("https://staff.example/invitation#synthetic-secret");
        Assert.False(await sender.SendStaffInvitationAsync(Email, link, TimeSpan.FromHours(48), CancellationToken.None));
        var json = JsonNode.Parse(Assert.Single(handler.Received).Body)!;
        foreach (var part in new[] { "text", "html" })
        {
            Assert.Contains(link.AbsoluteUri, json[part]!.GetValue<string>(), StringComparison.Ordinal);
            Assert.Contains("48 hours", json[part]!.GetValue<string>(), StringComparison.Ordinal);
        }

        Assert.DoesNotContain("synthetic-secret", string.Concat(logs.Lines), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DeletionNotice.Requested, "will be deleted", "Keep my account")]
    [InlineData(DeletionNotice.Cancelled, "will not be deleted", "chose to keep")]
    [InlineData(DeletionNotice.Completed, "was deleted", "personal data were deleted")]
    [InlineData(DeletionNotice.AppleIdDeleted, "will be deleted", "Forgot password")]
    public async Task EachDeletionNoticeSaysWhatHappenedAsync(DeletionNotice notice, string subject, string text)
    {
        var (sender, handler, _) = Create((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var deletesAt = new DateTimeOffset(2027, 1, 31, 10, 0, 0, TimeSpan.Zero);

        Assert.True(await sender.SendDeletionNoticeAsync(Email, notice, deletesAt, CancellationToken.None));

        var json = JsonNode.Parse(Assert.Single(handler.Received).Body)!;
        Assert.Contains(subject, json["subject"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(text, json["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(text, json["html"]!.GetValue<string>(), StringComparison.Ordinal);
        if (notice is DeletionNotice.Requested or DeletionNotice.AppleIdDeleted)
        {
            Assert.Contains("31 January 2027", json["text"]!.GetValue<string>(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task APasswordAddedNoticeSaysHowToSignInAsync()
    {
        var (sender, handler, _) = Create((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        Assert.True(await sender.SendPasswordAddedAsync(Email,
            new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero), CancellationToken.None));

        var json = JsonNode.Parse(Assert.Single(handler.Received).Body)!;
        Assert.Contains("password was added", json["subject"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("1 January 2027 at 10:00 UTC", json["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("If this was not you", json["html"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DeactivationNotice.Deactivated, "is deactivated", "Nothing was deleted")]
    [InlineData(DeactivationNotice.Reactivated, "is active again", "reactivated your WeCan account")]
    public async Task EachDeactivationNoticeSaysWhatHappenedAsync(DeactivationNotice notice, string subject,
        string text)
    {
        var (sender, handler, _) = Create((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        Assert.True(await sender.SendDeactivationNoticeAsync(Email, notice,
            new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero), CancellationToken.None));

        var json = JsonNode.Parse(Assert.Single(handler.Received).Body)!;
        Assert.Contains(subject, json["subject"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(text, json["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(text, json["html"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EachModerationNoticeNamesTheRuleAndTheNextStepAsync()
    {
        (ModerationNotice Notice, string Subject, string Text, string Next)[] notices =
        [
            (new ModerationNotice.Warned(ReportReason.Scam), "warning", "scams and asking for money", "contact WeCan support"),
            (new ModerationNotice.Suspended(ReportReason.Harassment,
                new DateTimeOffset(2027, 1, 8, 10, 0, 0, TimeSpan.Zero)), "is suspended",
                "until 8 January 2027 at 10:00 UTC, because it broke our rule on harassment",
                "ask our team to look at it again"),
            (new ModerationNotice.Banned(ReportReason.Impersonation), "is banned",
                "pretending to be somebody else", "ask our team to look at it again"),
            (new ModerationNotice.RestrictionEnded(), "again", "You can sign in again", "Your profile stays hidden"),
            (new ModerationNotice.AppealRefused(), "answer to your appeal", "stays as it is", "to delete your account")
        ];
        foreach (var (notice, subject, text, next) in notices)
        {
            var (sender, handler, _) = Create((_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

            Assert.True(await sender.SendModerationNoticeAsync(Email, notice, CancellationToken.None));

            var json = JsonNode.Parse(Assert.Single(handler.Received).Body)!;
            Assert.Contains(subject, json["subject"]!.GetValue<string>(), StringComparison.Ordinal);
            foreach (var body in new[] { json["text"]!.GetValue<string>(), json["html"]!.GetValue<string>() })
            {
                Assert.Contains(text, body, StringComparison.Ordinal);
                Assert.Contains(next, body, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task RejectedEmailIsUnavailableAsync(HttpStatusCode status)
    {
        var (sender, handler, logs) = Create((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent($"{{\"message\":\"{Email} {Code}\"}}")
        }));
        Assert.False(await sender.SendRegistrationCodeAsync(Email, Code, TimeSpan.FromMinutes(5), CancellationToken.None));
        Assert.Single(handler.Received);
        AssertRedacted(Assert.Single(logs.Lines));
    }

    [Fact]
    public async Task UnreachableProviderIsUnavailableAsync()
    {
        var (sender, _, logs) = Create((_, _) => throw new HttpRequestException($"{Email} {Code}"));
        Assert.False(await sender.SendRegistrationCodeAsync(Email, Code, TimeSpan.FromMinutes(5), CancellationToken.None));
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
        Assert.False(await sender.SendRegistrationCodeAsync(Email, Code, TimeSpan.FromMinutes(5), CancellationToken.None));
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
            sender.SendRegistrationCodeAsync(Email, Code, TimeSpan.FromMinutes(5), source.Token));
        Assert.Empty(logs.Lines);
    }

    private static void AssertRedacted(string line)
    {
        Assert.DoesNotContain(Email, line, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, line, StringComparison.Ordinal);
        Assert.DoesNotContain("re_synthetic_key", line, StringComparison.Ordinal);
    }
}
