using System.Net;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Login.Cleanup;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.SessionConfirmationApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// CompleteSessionConfirmation: the code of the page makes the calling session count as recently signed in, once,
/// only for that session, and without a second session.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CompleteSessionConfirmationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var tokens = await TokensAsync(browser, email);
        using var client = AccountDeletionApi.Client(api.Registration, tokens);
        var session = SessionsApi.Session(tokens);
        var signedInAt = await api.Registration.ScalarAsync<DateTime>(
            "SELECT created_at FROM wecan.user_sessions WHERE id = $1", session);
        var endsAt = await api.Registration.ScalarAsync<DateTime>(
            "SELECT expires_at FROM wecan.user_sessions WHERE id = $1", session);
        var notices = Notices(api, email);
        LetTheSignInAge(api.Registration);
        using var before = await AccountDeactivationApi.DeactivateAsync(client);
        await RegistrationApi.AssertProblemAsync(before, HttpStatusCode.Forbidden, "recent_sign_in_required");

        var code = await ProveAsync(browser, await StartedAsync(client), email);
        // The proof on the page alone changes nothing.
        using var halfway = await AccountDeactivationApi.DeactivateAsync(client);
        await RegistrationApi.AssertProblemAsync(halfway, HttpStatusCode.Forbidden, "recent_sign_in_required");
        var now = api.Registration.Clock.GetUtcNow();
        using var response = await CompleteAsync(client, code);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal(["confirmedUntil"], body.Select(member => member.Key));
        Assert.Equal(now + SessionConfirmationRules.RecentConfirmation,
            body["confirmedUntil"]!.GetValue<DateTimeOffset>(), TimeSpan.FromMilliseconds(1));

        // Still the one session, with its real sign-in time and end, and no new-device email.
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1", userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE id = $1 AND created_at = $2 AND expires_at = $3",
            session, signedInAt, endsAt));
        Assert.Equal(notices, Notices(api, email));
        Assert.Equal(1, await ConfirmedEventsAsync(api.Registration, userId));

        // The change now works with the same access token.
        using var after = await AccountDeactivationApi.DeactivateAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, after.StatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var code = await ProveAsync(browser, await StartedAsync(client), email);

        // No token, or a WeCan token without the scope.
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await CompleteAsync(anonymous, code);
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);
        using var reader = SessionsApi.Device(api, await SignInApi.TokensAsync(browser, email));
        using var unscoped = await CompleteAsync(reader, code);
        await RegistrationApi.AssertProblemAsync(unscoped, HttpStatusCode.Forbidden, "forbidden");

        // A malformed code or verifier is looked up nowhere.
        await AssertInvalidAsync(await CompleteAsync(client, "nonsense"));
        await AssertInvalidAsync(await CompleteAsync(client, code, "short"));
        await AssertInvalidAsync(await CompleteAsync(client, ExternalSignInRules.GenerateSecret()));

        // A suspended account.
        await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", userId);
        using var suspended = await CompleteAsync(client, code);
        await RegistrationApi.AssertProblemAsync(suspended, HttpStatusCode.Forbidden, "forbidden");
        Assert.Equal(0, await ConfirmedEventsAsync(api.Registration, userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND confirmed_at IS NOT NULL", userId));
    }

    [Fact]
    public async Task ACodeWorksOnceAndOnlyForItsSessionAndVerifierAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        using var otherDevice = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        LetTheSignInAge(api.Registration);

        // A wrong verifier ends the code.
        var guessed = await ProveAsync(browser, await StartedAsync(client), email);
        await AssertInvalidAsync(await CompleteAsync(client, guessed, TokenServerHost.Verifier));
        await AssertInvalidAsync(await CompleteAsync(client, guessed));

        // So does another device of the same account, which is not confirmed by it.
        var foreign = await ProveAsync(browser, await StartedAsync(client), email);
        await AssertInvalidAsync(await CompleteAsync(otherDevice, foreign));
        await AssertInvalidAsync(await CompleteAsync(client, foreign));
        Assert.Equal(0, await ConfirmedEventsAsync(api.Registration, userId));

        // Two uses at once confirm the session once.
        var twice = await ProveAsync(browser, await StartedAsync(client), email);
        var answers = await Task.WhenAll(CompleteAsync(client, twice), CompleteAsync(client, twice));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest],
            answers.Select(answer => answer.StatusCode).Order());
        Assert.Equal(1, await ConfirmedEventsAsync(api.Registration, userId));
        foreach (var answer in answers)
        {
            answer.Dispose();
        }

        using var other = await AccountDeactivationApi.DeactivateAsync(otherDevice);
        await RegistrationApi.AssertProblemAsync(other, HttpStatusCode.Forbidden, "recent_sign_in_required");
    }

    [Fact]
    public async Task TimeEndsTheConfirmationTheCodeAndTheirEffectAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        var tokens = await TokensAsync(browser, email);
        using var client = AccountDeletionApi.Client(api.Registration, tokens);

        // The page opened too late, and a password entered too late.
        var late = await StartedAsync(client);
        var hidden = await OpenAsync(browser, late);
        api.Registration.Clock.Advance(SessionConfirmationRules.ConfirmationLifetime);
        using var opened = await browser.GetAsync(TokenServerHost.AuthorizeUri(Request(late)));
        AssertReturnedError(opened, "invalid_request");
        using var posted = await SignInApi.SubmitAsync(browser, hidden, email,
            RegistrationCompletionApi.StrongPassword);
        AssertReturnedError(posted, "invalid_request");

        // The code redeemed too late.
        var code = await ProveAsync(browser, await StartedAsync(client), email);
        api.Registration.Clock.Advance(SessionConfirmationRules.CodeLifetime);
        await AssertInvalidAsync(await CompleteAsync(client, code));

        // A confirmation counts for ten minutes, like a sign-in.
        using var refreshed = await SignInApi.RefreshAsync(browser, tokens["refresh_token"]!.GetValue<string>());
        using var renewed = AccountDeletionApi.Client(api.Registration,
            await RegistrationApi.ReadObjectAsync(refreshed));
        var fresh = await ProveAsync(browser, await StartedAsync(renewed), email);
        using var confirmed = await CompleteAsync(renewed, fresh);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        LetTheSignInAge(api.Registration);
        using var tooLate = await AccountDeactivationApi.DeactivateAsync(renewed);
        await RegistrationApi.AssertProblemAsync(tooLate, HttpStatusCode.Forbidden, "recent_sign_in_required");

        // The hourly cleanup removes what is over, and nothing of the session.
        api.Registration.Clock.Advance(TimeSpan.FromHours(2));
        await using var scope = api.Registration.Host.Services.CreateAsyncScope();
        var report = await scope.ServiceProvider.GetRequiredService<ISessionCleanup>()
            .PurgeAsync(CancellationToken.None);
        Assert.True(report.Confirmations >= 3);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.user_sessions s WHERE s.user_id = $1 AND s.confirmed_at IS NOT NULL
              AND NOT EXISTS (SELECT FROM wecan.session_confirmations c WHERE c.session_id = s.id)
            """, userId));
    }

    [Theory]
    [InlineData("UPDATE wecan.users SET security_stamp = 'after-a-reset' WHERE id = $1")]
    [InlineData("UPDATE wecan.user_sessions SET revoked_at = now() + interval '1 day' WHERE user_id = $1")]
    public async Task ANewPasswordOrASignOutEndsItAsync(string change)
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        using var client = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var hidden = await OpenAsync(browser, await StartedAsync(client));
        using var second = AccountDeletionApi.Client(api.Registration, await TokensAsync(browser, email));
        var code = await ProveAsync(browser, await StartedAsync(second), email);

        await api.Registration.ExecuteAsync(change, userId);

        // Before the password is entered, and after.
        using var posted = await SignInApi.SubmitAsync(browser, hidden, email,
            RegistrationCompletionApi.StrongPassword);
        AssertReturnedError(posted, "invalid_request");
        using var completed = await CompleteAsync(second, code);
        Assert.Contains(completed.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized });
        Assert.Equal(0, await ConfirmedEventsAsync(api.Registration, userId));
    }

    private static int Notices(SignInApi api, string email) => api.Registration.Sender.NewDevices.Count(notice =>
        string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase));
}
