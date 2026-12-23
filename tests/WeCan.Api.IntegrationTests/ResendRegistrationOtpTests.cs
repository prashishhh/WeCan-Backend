using System.Net;
using System.Text.Json.Nodes;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class ResendRegistrationOtpTests : IAsyncDisposable
{
    private readonly RegistrationApi api = new();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    private static string WrongCode(string code) => code == "000000" ? "000001" : "000000";

    [Fact]
    public async Task SuccessAsync()
    {
        var address = RegistrationApi.NewAddress();
        using var client = api.Host.CreateClient();
        JsonObject started;
        using (var start = await RegistrationApi.StartAsync(client, address))
        {
            started = await RegistrationApi.ReadObjectAsync(start);
        }

        var draft = Guid.Parse(started["registrationId"]!.GetValue<string>());
        var oldCode = api.Sender.LastCodeFor(address);
        api.Clock.Advance(TimeSpan.FromSeconds(60));

        using var response = await RegistrationApi.ResendAsync(client, draft);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.True(JsonNode.DeepEquals(started, body));
        Assert.Equal(2, api.Sender.Sent.Count);
        var (email, newCode) = api.Sender.Sent.Last();
        Assert.Equal(address.Replace("Example.COM", "example.com", StringComparison.Ordinal), email);
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.verification_challenges
            WHERE pending_registration_id = $1 AND invalidated_at IS NULL AND created_at = $2
            """, draft, api.Clock.GetUtcNow()));
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.verification_challenges
            WHERE pending_registration_id = $1 AND invalidated_at = $2
            """, draft, api.Clock.GetUtcNow()));
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations
            WHERE id = $1 AND expires_at = $2
            """, draft, api.Clock.GetUtcNow() - TimeSpan.FromSeconds(60) + TimeSpan.FromHours(24)));

        if (oldCode != newCode)
        {
            using var stale = await RegistrationApi.VerifyAsync(client, draft, oldCode);
            await RegistrationApi.AssertProblemAsync(stale, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        }

        using var verified = await RegistrationApi.VerifyAsync(client, draft, newCode);
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"registrationId":"not-a-guid"}""")]
    [InlineData("""{"registrationId":"00000000-0000-0000-0000-000000000000"}""")]
    [InlineData("""{"registrationId":"4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01","email":"other@example.com"}""")]
    [InlineData("""{"registrationId":"4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01","method":"email"}""")]
    [InlineData("not json")]
    [InlineData("")]
    public async Task DeniedAsync(string json)
    {
        using var client = api.Host.CreateClient();
        using var response = await RegistrationApi.PostAsync(client, RegistrationApi.ResendRoute, json);
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        Assert.DoesNotContain("example.com", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(api.Sender.Sent);
    }

    [Fact]
    public async Task CooldownAppliesAcrossStartAndResendAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, _) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        api.Clock.Advance(TimeSpan.FromSeconds(59));
        using var response = await RegistrationApi.ResendAsync(client, draft);
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal("1", response.Headers.GetValues("Retry-After").Single());
        Assert.Single(api.Sender.Sent);
    }

    [Fact]
    public async Task HourlyQuotaIsSharedWithStartAsync()
    {
        var address = RegistrationApi.NewAddress();
        using var client = api.Host.CreateClient();
        var (draft, _) = await api.StartedAsync(client, address);
        for (var resend = 0; resend < 4; resend++)
        {
            api.Clock.Advance(TimeSpan.FromSeconds(61));
            using var accepted = await RegistrationApi.ResendAsync(client, draft);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromSeconds(61));
        using var limited = await RegistrationApi.ResendAsync(client, draft);
        await RegistrationApi.AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        using var start = await RegistrationApi.StartAsync(client, address);
        await RegistrationApi.AssertProblemAsync(start, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(5, api.Sender.Sent.Count);
    }

    [Fact]
    public async Task UnknownDraftSendsNothingAsync()
    {
        using var client = api.Host.CreateClient();
        using var response = await RegistrationApi.ResendAsync(client, Guid.NewGuid());
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "registration_expired");
        Assert.Empty(api.Sender.Sent);
    }

    [Fact]
    public async Task ExpiredDraftSendsNothingAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, _) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        api.Clock.Advance(TimeSpan.FromHours(24));
        using var response = await RegistrationApi.ResendAsync(client, draft);
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "registration_expired");
        Assert.Single(api.Sender.Sent);
    }

    [Fact]
    public async Task VerifiedDraftSendsNothingAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        using (var verified = await RegistrationApi.VerifyAsync(client, draft, code))
        {
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromSeconds(61));
        using var response = await RegistrationApi.ResendAsync(client, draft);
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "registration_expired");
        Assert.Single(api.Sender.Sent);
    }

    [Fact]
    public async Task NewCodeWorksAfterFiveWrongGuessesAsync()
    {
        var address = RegistrationApi.NewAddress();
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, address);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await RegistrationApi.VerifyAsync(client, draft, WrongCode(code));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromSeconds(61));
        using (var resent = await RegistrationApi.ResendAsync(client, draft))
        {
            Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        }

        using var response = await RegistrationApi.VerifyAsync(client, draft, api.Sender.LastCodeFor(address));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task RetryWithTheSameKeySendsOnceAsync()
    {
        var key = Guid.NewGuid().ToString();
        using var client = api.Host.CreateClient();
        var (draft, _) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        api.Clock.Advance(TimeSpan.FromSeconds(61));
        using var first = await RegistrationApi.ResendAsync(client, draft, key);
        using var retry = await RegistrationApi.ResendAsync(client, draft, key);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        Assert.True(JsonNode.DeepEquals(await RegistrationApi.ReadObjectAsync(first),
            await RegistrationApi.ReadObjectAsync(retry)));
        Assert.Equal(2, api.Sender.Sent.Count);

        // The same key on another operation is a separate key.
        using var start = await RegistrationApi.StartAsync(client, RegistrationApi.NewAddress(), key);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
    }

    [Fact]
    public async Task KeyReusedForAnotherDraftIsRefusedAsync()
    {
        var key = Guid.NewGuid().ToString();
        using var client = api.Host.CreateClient();
        var (first, _) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        var (second, _) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        api.Clock.Advance(TimeSpan.FromSeconds(61));
        using (var accepted = await RegistrationApi.ResendAsync(client, first, key))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        using var reused = await RegistrationApi.ResendAsync(client, second, key);
        await RegistrationApi.AssertProblemAsync(reused, HttpStatusCode.Conflict, "idempotency_key_reused");
        Assert.Equal(3, api.Sender.Sent.Count);
    }

    [Fact]
    public async Task ClientAddressLimitIsSharedWithStartAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, _) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        for (var attempt = 1; attempt < 30; attempt++)
        {
            using var rejected = await RegistrationApi.ResendAsync(client, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromSeconds(61));
        using var limited = await RegistrationApi.ResendAsync(client, draft);
        await RegistrationApi.AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Single(api.Sender.Sent);
    }
}
