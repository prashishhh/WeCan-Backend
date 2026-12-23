using System.Net;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.PasswordResetApi;
using static WeCan.Api.IntegrationTests.SessionsApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// VerifyPasswordResetOtp end to end: a right code gives one reset token; wrong, old and ended codes give none.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class VerifyPasswordResetOtpTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();
        var resetId = await StartedAsync(client, email);
        var code = await EmailedCodeAsync(api.Registration, email);

        using var verified = await VerifyAsync(client, resetId, code);

        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var body = await RegistrationApi.ReadObjectAsync(verified);
        Assert.True(PasswordResetRules.IsWellFormedToken(body["resetToken"]!.GetValue<string>()));
        Assert.Equal("setPassword", body["nextStep"]!.GetValue<string>());
        Assert.Equal(api.Registration.Clock.GetUtcNow() + PasswordResetRules.TokenLifetime,
            body["tokenExpiresAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.password_reset_tokens WHERE user_id = $1 AND revoked_at IS NULL
            """, userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, LoginEvents.PasswordResetVerified));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        using var client = api.Registration.Host.CreateClient();

        using var unknown = await VerifyAsync(client, Guid.NewGuid(), "123456");
        await RegistrationApi.AssertProblemAsync(unknown, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        using var shortCode = await VerifyAsync(client, Guid.NewGuid(), "12345");
        Assert.Equal(HttpStatusCode.BadRequest, shortCode.StatusCode);
    }

    [Fact]
    public async Task WrongCodesEndTheCodeAfterFiveGuessesAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();
        var resetId = await StartedAsync(client, email);
        var code = await EmailedCodeAsync(api.Registration, email);
        var wrong = code == "000000" ? "111111" : "000000";

        for (var guess = 0; guess < 5; guess++)
        {
            using var rejected = await VerifyAsync(client, resetId, wrong);
            await RegistrationApi.AssertProblemAsync(rejected, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        }

        using var late = await VerifyAsync(client, resetId, code);
        await RegistrationApi.AssertProblemAsync(late, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        Assert.Equal(5, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2
            """, userId, LoginEvents.PasswordResetCodeRejected));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.password_reset_tokens WHERE user_id = $1", userId));
    }

    [Fact]
    public async Task ANewCodeEndsTheEarlierOneAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();

        var firstId = await StartedAsync(client, email);
        var firstCode = await EmailedCodeAsync(api.Registration, email);
        api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        var secondId = await StartedAsync(client, email);
        var secondCode = await EmailedCodeAsync(api.Registration, email, 2);

        using var ended = await VerifyAsync(client, firstId, firstCode);
        await RegistrationApi.AssertProblemAsync(ended, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        await TokenAsync(client, secondId, secondCode);
    }
}
