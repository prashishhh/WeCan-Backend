using System.Net;
using System.Text.Json.Nodes;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class VerifyRegistrationOtpTests : IAsyncDisposable
{
    private readonly RegistrationApi api = new();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    private static string Delivery(string address) =>
        address.Replace("Example.COM", "example.com", StringComparison.Ordinal);

    private static string WrongCode(string code) => code == "000000" ? "000001" : "000000";

    private Task<long> ActiveTokensAsync(Guid draft) => api.CountAsync("""
        SELECT count(*) FROM wecan.registration_tokens WHERE pending_registration_id = $1 AND revoked_at IS NULL
        """, draft);

    [Fact]
    public async Task SuccessAsync()
    {
        var address = RegistrationApi.NewAddress();
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, address);
        var started = api.Clock.GetUtcNow();
        api.Clock.Advance(TimeSpan.FromSeconds(30));

        using var response = await RegistrationApi.VerifyAsync(client, draft, code);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal(5, body.Count);
        Assert.Equal("verified", body["status"]!.GetValue<string>());
        Assert.Equal("personalDetails", body["nextStep"]!.GetValue<string>());
        var token = body["registrationToken"]!.GetValue<string>();
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        Assert.Equal("2027-01-01T10:30:30Z", body["tokenExpiresAt"]!.GetValue<string>());
        Assert.Equal("2027-01-02T10:00:00Z", body["draftExpiresAt"]!.GetValue<string>());

        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations
            WHERE id = $1 AND verified_at = $2 AND expires_at = $3
            """, draft, api.Clock.GetUtcNow(), started + TimeSpan.FromHours(24)));
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.verification_challenges
            WHERE pending_registration_id = $1 AND invalidated_at = $2 AND failed_attempts = 0
            """, draft, api.Clock.GetUtcNow()));
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.registration_tokens
            WHERE pending_registration_id = $1 AND revoked_at IS NULL AND length(token_verifier) = 32
              AND position(convert_to($2, 'UTF8') IN token_verifier) = 0
              AND expires_at = issued_at + interval '30 minutes'
            """, draft, token));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"registrationId":"4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01"}""")]
    [InlineData("""{"otp":"123456"}""")]
    [InlineData("""{"registrationId":"not-a-guid","otp":"123456"}""")]
    [InlineData("""{"registrationId":"00000000-0000-0000-0000-000000000000","otp":"123456"}""")]
    [InlineData("""{"registrationId":"4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01","otp":123456}""")]
    [InlineData("""{"registrationId":"4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01","otp":"12345"}""")]
    [InlineData("""{"registrationId":"4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01","otp":"12345a"}""")]
    [InlineData("""{"registrationId":"4b0e7a62-6c1f-4f0e-9d55-2f7c2b8a1e01","otp":"123456","verified":true}""")]
    [InlineData("not json")]
    [InlineData("")]
    public async Task DeniedAsync(string json)
    {
        using var client = api.Host.CreateClient();
        using var response = await RegistrationApi.PostAsync(client, RegistrationApi.VerifyRoute, json);
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        Assert.DoesNotContain("registrationToken", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedCodeIsNotCountedAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        for (var attempt = 0; attempt < 6; attempt++)
        {
            using var malformed = await RegistrationApi.VerifyAsync(client, draft, "12345");
            await RegistrationApi.AssertProblemAsync(malformed, HttpStatusCode.BadRequest, "invalid_input");
        }

        using var response = await RegistrationApi.VerifyAsync(client, draft, code);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task FifthWrongGuessEndsTheCodeAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var wrong = await RegistrationApi.VerifyAsync(client, draft, WrongCode(code));
            await RegistrationApi.AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "invalid_or_expired_code");
            Assert.Equal(attempt, await api.CountAsync(
                "SELECT failed_attempts::bigint FROM wecan.verification_challenges WHERE pending_registration_id = $1",
                draft));
        }

        using var late = await RegistrationApi.VerifyAsync(client, draft, code);
        await RegistrationApi.AssertProblemAsync(late, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        Assert.Equal(0, await ActiveTokensAsync(draft));
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND verified_at IS NULL
            """, draft));
    }

    [Fact]
    public async Task FourWrongGuessesStillAllowTheRightCodeAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var wrong = await RegistrationApi.VerifyAsync(client, draft, WrongCode(code));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        using var response = await RegistrationApi.VerifyAsync(client, draft, code);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CodeWorksOnceAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        using (var first = await RegistrationApi.VerifyAsync(client, draft, code))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        }

        using var replay = await RegistrationApi.VerifyAsync(client, draft, code);
        await RegistrationApi.AssertProblemAsync(replay, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.registration_tokens WHERE pending_registration_id = $1", draft));
    }

    [Fact]
    public async Task CodeExpiresAfterFiveMinutesAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        using var response = await RegistrationApi.VerifyAsync(client, draft, code);
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_or_expired_code");
    }

    [Fact]
    public async Task CodeWorksUntilTheLastMomentAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        api.Clock.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromMilliseconds(1));
        using var response = await RegistrationApi.VerifyAsync(client, draft, code);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task UnknownDraftLooksLikeAWrongCodeAsync()
    {
        using var client = api.Host.CreateClient();
        using var response = await RegistrationApi.VerifyAsync(client, Guid.NewGuid(), "123456");
        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_or_expired_code");
    }

    [Fact]
    public async Task ExistingAccountIsSentToSignInWithoutATokenAsync()
    {
        const string account = "00000000-0000-0000-0000-000000000004";
        var address = RegistrationApi.NewAddress("Member");
        var delivery = Delivery(address);
        await api.ExecuteAsync("""
            UPDATE wecan.users SET email = $1, normalized_email = upper($1), email_confirmed = true WHERE id = $2::uuid
            """, delivery, account);
        try
        {
            using var client = api.Host.CreateClient();
            var (draft, code) = await api.StartedAsync(client, address.ToLowerInvariant());
            using var response = await RegistrationApi.VerifyAsync(client, draft, code);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await RegistrationApi.ReadObjectAsync(response);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"status":"accountExists","nextStep":"signIn"}"""), body));
            Assert.Equal(0, await api.CountAsync(
                "SELECT count(*) FROM wecan.registration_tokens WHERE pending_registration_id = $1", draft));
            Assert.Equal(1, await api.CountAsync("""
                SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND verified_at IS NULL
                """, draft));

            using var replay = await RegistrationApi.VerifyAsync(client, draft, code);
            await RegistrationApi.AssertProblemAsync(replay, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        }
        finally
        {
            await api.ExecuteAsync("""
                UPDATE wecan.users SET email = NULL, normalized_email = NULL, email_confirmed = false
                WHERE id = $1::uuid
                """, account);
        }
    }

    [Fact]
    public async Task VerifyingAgainResumesTheEarlierDraftAsync()
    {
        var address = RegistrationApi.NewAddress();
        using var client = api.Host.CreateClient();
        var (first, firstCode) = await api.StartedAsync(client, address);
        string firstToken;
        using (var verified = await RegistrationApi.VerifyAsync(client, first, firstCode))
        {
            firstToken = (await RegistrationApi.ReadObjectAsync(verified))["registrationToken"]!.GetValue<string>();
        }

        // A new start alone changes nothing for the verified draft.
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        var (second, secondCode) = await api.StartedAsync(client, address.ToUpperInvariant());
        Assert.Equal(1, await ActiveTokensAsync(first));

        using var response = await RegistrationApi.VerifyAsync(client, second, secondCode);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal("registrationPending", body["status"]!.GetValue<string>());
        Assert.Equal("resumeRegistration", body["nextStep"]!.GetValue<string>());
        Assert.NotEqual(firstToken, body["registrationToken"]!.GetValue<string>());
        Assert.Equal("2027-01-02T10:00:00Z", body["draftExpiresAt"]!.GetValue<string>());
        Assert.Equal(1, await ActiveTokensAsync(first));
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.registration_tokens
            WHERE pending_registration_id = $1 AND revoked_at = $2
            """, first, api.Clock.GetUtcNow()));
        Assert.Equal(0, await api.CountAsync(
            "SELECT count(*) FROM wecan.registration_tokens WHERE pending_registration_id = $1", second));
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND verified_at IS NULL", second));
    }

    [Fact]
    public async Task TokenNeverOutlivesTheDraftAsync()
    {
        var address = RegistrationApi.NewAddress();
        using var client = api.Host.CreateClient();
        var (first, firstCode) = await api.StartedAsync(client, address);
        using (var verified = await RegistrationApi.VerifyAsync(client, first, firstCode))
        {
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(2));
        var (second, secondCode) = await api.StartedAsync(client, address);
        using var response = await RegistrationApi.VerifyAsync(client, second, secondCode);

        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal("registrationPending", body["status"]!.GetValue<string>());
        Assert.Equal("2027-01-02T10:00:00Z", body["tokenExpiresAt"]!.GetValue<string>());
        Assert.Equal("2027-01-02T10:00:00Z", body["draftExpiresAt"]!.GetValue<string>());
    }

    [Fact]
    public async Task ExpiredVerifiedDraftIsNotResumedAsync()
    {
        var address = RegistrationApi.NewAddress();
        using var client = api.Host.CreateClient();
        var (first, firstCode) = await api.StartedAsync(client, address);
        using (var verified = await RegistrationApi.VerifyAsync(client, first, firstCode))
        {
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromHours(24));
        var (second, secondCode) = await api.StartedAsync(client, address);
        using var response = await RegistrationApi.VerifyAsync(client, second, secondCode);

        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal("verified", body["status"]!.GetValue<string>());
        Assert.Equal(1, await ActiveTokensAsync(second));
    }

    [Fact]
    public async Task ConcurrentCorrectAttemptsIssueOneTokenAsync()
    {
        using var client = api.Host.CreateClient();
        var (draft, code) = await api.StartedAsync(client, RegistrationApi.NewAddress());
        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => RegistrationApi.VerifyAsync(client, draft, code)));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Equal(1, await api.CountAsync(
                "SELECT count(*) FROM wecan.registration_tokens WHERE pending_registration_id = $1", draft));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task ClientAddressLimitStopsGuessingAsync()
    {
        using var client = api.Host.CreateClient();
        for (var attempt = 0; attempt < 60; attempt++)
        {
            using var rejected = await RegistrationApi.VerifyAsync(client, Guid.NewGuid(), "123456");
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        using var limited = await RegistrationApi.VerifyAsync(client, Guid.NewGuid(), "123456");
        await RegistrationApi.AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
    }
}
