using System.Net;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.PasswordResetApi;
using static WeCan.Api.IntegrationTests.SessionsApi;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// StartPasswordReset end to end: codes go only to active accounts, and the answer never tells which.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class StartPasswordResetTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();

        using var started = await StartAsync(client, email.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        Assert.Equal("no-store, no-cache", started.Headers.CacheControl?.ToString());
        var body = await RegistrationApi.ReadObjectAsync(started);
        Assert.Equal("email", body["deliveryChannel"]!.GetValue<string>());
        Assert.Equal("verifyOtp", body["nextStep"]!.GetValue<string>());
        Assert.Equal(600, body["otpExpiresInSeconds"]!.GetValue<int>());
        Assert.Equal(60, body["resendAvailableInSeconds"]!.GetValue<int>());
        Assert.DoesNotContain(email.Split('@')[0], body["maskedDestination"]!.GetValue<string>(),
            StringComparison.OrdinalIgnoreCase);
        var code = await EmailedCodeAsync(api.Registration, email);
        Assert.Matches("^[0-9]{6}$", code);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.verification_challenges
            WHERE id = $1 AND user_id = $2 AND purpose = 2 AND invalidated_at IS NULL
            """, body["resetId"]!.GetValue<Guid>(), userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, LoginEvents.PasswordResetRequested));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        // The routes do not exist while the token server is off.
        await using var off = new RegistrationApi();
        using var offClient = off.Host.CreateClient();
        using var missing = await StartAsync(offClient, RegistrationApi.NewAddress());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        // A second request within the minute is limited, with or without an account.
        await using var api = new SignInApi();
        var (email, _) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();
        await StartedAsync(client, email);
        using var again = await StartAsync(client, email);
        Assert.Equal(HttpStatusCode.TooManyRequests, again.StatusCode);
        Assert.NotNull(again.Headers.RetryAfter);
        await EmailedCodeAsync(api.Registration, email);
        await SettleAsync();
        Assert.Single(api.Registration.Sender.ResetCodes);
    }

    [Fact]
    public async Task UnknownAndDeletedAccountsGetTheSameAnswerAndNoCodeAsync()
    {
        await using var api = new SignInApi();
        // Suspended and banned people do get a code: with it they prove who they are on the account page.
        var (deleted, deletedId) = await api.RegisterAsync();
        await AccountDeletionApi.ScheduleAsync(api.Registration, deleted);
        api.Registration.Clock.Advance(Domain.Features.Users.AccountDeletionRules.RecoveryWindow
            + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(api.Registration);
        var (email, userId) = await AccountAsync(api);
        var nobody = RegistrationApi.NewAddress();
        using var client = api.Registration.Host.CreateClient();

        var answers = new List<System.Text.Json.Nodes.JsonObject>();
        foreach (var login in new[] { email, nobody, deleted })
        {
            using var response = await StartAsync(client, login);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            var body = await RegistrationApi.ReadObjectAsync(response);
            body.Remove("resetId");
            body.Remove("maskedDestination");
            answers.Add(body);
        }

        Assert.All(answers, answer => Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(answers[0], answer)));
        await EmailedCodeAsync(api.Registration, email);
        await SettleAsync();
        Assert.Single(api.Registration.Sender.ResetCodes);

        // Every request counts toward its address's send limit, with or without an account.
        foreach (var login in new[] { email, nobody, deleted })
        {
            using var again = await StartAsync(client, login);
            Assert.Equal(HttpStatusCode.TooManyRequests, again.StatusCode);
            Assert.NotNull(again.Headers.RetryAfter);
        }

        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.verification_challenges WHERE user_id = $1", deletedId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.verification_challenges WHERE user_id = $1", userId));
    }

    [Fact]
    public async Task ResetAndSignUpShareOneSendLimitPerAddressAsync()
    {
        await using var api = new SignInApi();
        var (email, _) = await AccountAsync(api);
        using var client = api.Registration.Host.CreateClient();

        await StartedAsync(client, email);
        using var signUp = await RegistrationApi.StartAsync(client, email);

        Assert.Equal(HttpStatusCode.TooManyRequests, signUp.StatusCode);
    }

    [Fact]
    public async Task MalformedRequestsAreRejectedAsync()
    {
        await using var api = new SignInApi();
        using var client = api.Registration.Host.CreateClient();

        foreach (var login in new[] { "", "not-an-address", "+977 1 4123456", "9841234567" })
        {
            using var response = await StartAsync(client, login);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using var shortCode = await VerifyAsync(client, Guid.NewGuid(), "12345");
        Assert.Equal(HttpStatusCode.BadRequest, shortCode.StatusCode);
        using var extra = await RegistrationApi.PostAsync(client, StartRoute,
            """{"login":"a@example.com","email":"b@example.com"}""");
        Assert.Equal(HttpStatusCode.BadRequest, extra.StatusCode);
        Assert.Empty(api.Registration.Sender.ResetCodes);
    }

    [Fact]
    public async Task PhoneResetsAreUnavailableWithoutWhatsAppAsync()
    {
        await using var api = new SignInApi();
        using var client = api.Registration.Root.CreateClient();

        using var response = await StartAsync(client, RegistrationApi.NewPhone());

        await RegistrationApi.AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "delivery_unavailable");
    }
}
