using System.Net;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountDeletionApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// What follows a deletion request: the choice on the sign-in page, keeping the account, and the job that deletes it
/// for good once the 30 days have passed.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AccountDeletionTests
{
    [Fact]
    public async Task SigningInOffersTheChoiceAndOnlyKeepingTheAccountCancelsAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await ScheduleAsync(api.Registration, email);

        // The right password shows the choice and starts no session.
        using var browser = api.Browser();
        using var page = await SignInApi.SignInAsync(browser, email);
        var fields = await ChoiceAsync(page);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.Equal(4, await StatusAsync(api.Registration, userId));

        // A wrong password says nothing about the deletion.
        using var wrongBrowser = api.Browser();
        using var wrong = await SignInApi.SignInAsync(wrongBrowser, email, "not the password at all");
        Assert.DoesNotContain("deleted", await wrong.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // "Continue with deletion" goes back to the app with nothing changed.
        using var declined = await ChooseAsync(browser, fields, "keep-deletion");
        Assert.Equal("access_denied", SignInApi.ReturnParameters(declined)["error"]);
        Assert.Equal(4, await StatusAsync(api.Registration, userId));

        // "Keep my account" cancels the deletion and signs in.
        using var keepBrowser = api.Browser();
        using var keepPage = await SignInApi.SignInAsync(keepBrowser, email);
        var keep = await ChoiceAsync(keepPage);
        using var kept = await ChooseAsync(keepBrowser, keep, "keep-account");
        using var redeemed = await SignInApi.RedeemAsync(keepBrowser, SignInApi.ReturnParameters(kept)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.users
            WHERE id = $1 AND status = 1 AND deletion_requested_at IS NULL AND deletion_due_at IS NULL
            """, userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.DeletionCancelled));
        Assert.Contains(api.Registration.Sender.DeletionNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase)
            && notice.Notice == DeletionNotice.Cancelled);

        // The choice works once.
        using var replayBrowser = api.Browser();
        using var replay = await ChooseAsync(replayBrowser, keep, "keep-account");
        Assert.NotEqual(HttpStatusCode.Redirect, replay.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.DeletionCancelled));
    }

    [Fact]
    public async Task AChoiceThatIsOldForgedOrForAnotherPasswordKeepsNothingAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await ScheduleAsync(api.Registration, email);

        // Expired after five minutes.
        using var browser = api.Browser();
        using var page = await SignInApi.SignInAsync(browser, email);
        var fields = await ChoiceAsync(page);
        api.Registration.Clock.Advance(AccountDeletionRules.CancelChoiceLifetime + TimeSpan.FromSeconds(1));
        using var expired = await ChooseAsync(browser, fields, "keep-account");
        Assert.NotEqual(HttpStatusCode.Redirect, expired.StatusCode);

        // A made-up choice.
        using var forgedBrowser = api.Browser();
        using var forgedPage = await SignInApi.SignInAsync(forgedBrowser, email);
        var forged = (await ChoiceAsync(forgedPage))
            .Select(field => field.Key == "deletion" ? new KeyValuePair<string, string>("deletion",
                Domain.Features.Login.DeviceSessions.NewSelectionToken()) : field);
        using var made = await ChooseAsync(forgedBrowser, forged, "keep-account");
        Assert.NotEqual(HttpStatusCode.Redirect, made.StatusCode);

        // A choice made before the password changed.
        using var stampBrowser = api.Browser();
        using var stampPage = await SignInApi.SignInAsync(stampBrowser, email);
        var stamped = await ChoiceAsync(stampPage);
        await api.Registration.ExecuteAsync(
            "UPDATE wecan.users SET security_stamp = gen_random_uuid()::text WHERE id = $1", userId);
        using var changed = await ChooseAsync(stampBrowser, stamped, "keep-account");
        Assert.NotEqual(HttpStatusCode.Redirect, changed.StatusCode);

        Assert.Equal(4, await StatusAsync(api.Registration, userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.DeletionCancelled));
    }

    [Fact]
    public async Task AForgottenPasswordCanBeResetButOnlyTheChoiceKeepsTheAccountAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await ScheduleAsync(api.Registration, email);
        // Sign-up and reset codes share one send quota per address.
        api.Registration.Clock.Advance(SendQuota.Cooldown);
        using var app = api.Registration.Host.CreateClient();

        var resetId = await PasswordResetApi.StartedAsync(app, email);
        var token = await PasswordResetApi.TokenAsync(app, resetId,
            await PasswordResetApi.EmailedCodeAsync(api.Registration, email));
        using var completed = await PasswordResetApi.CompleteAsync(app, token, "a brand new passphrase for wecan");
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        Assert.Equal(4, await StatusAsync(api.Registration, userId));

        using var browser = api.Browser();
        using var page = await SignInApi.SignInAsync(browser, email, "a brand new passphrase for wecan");
        await ChoiceAsync(page);
    }

    [Fact]
    public async Task AfterThirtyDaysTheAccountIsDeletedAndItsContactsAreFreeAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        var username = await api.Registration.ScalarAsync<string>(
            "SELECT username FROM wecan.users WHERE id = $1", userId);
        await ScheduleAsync(api.Registration, email);

        // Not yet due: the job leaves the account.
        api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow - TimeSpan.FromMinutes(1));
        await CompleteDueAsync(api.Registration);
        Assert.Equal(4, await StatusAsync(api.Registration, userId));

        api.Registration.Clock.Advance(TimeSpan.FromMinutes(2));
        var now = api.Registration.Clock.GetUtcNow();
        Assert.True(await CompleteDueAsync(api.Registration) >= 1);

        // The row stays, without anything that names the person, so security records keep their account.
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.users
            WHERE id = $1 AND status = 5 AND deleted_at = $2 AND username IS NULL AND email IS NULL
              AND normalized_email IS NULL AND phone_number IS NULL AND password_hash IS NULL
              AND deletion_requested_at IS NULL AND deletion_due_at IS NULL
            """, userId, now));
        foreach (var table in new[] { "user_profiles", "user_logins", "user_claims", "user_tokens" })
        {
            Assert.Equal(0, await api.Registration.CountAsync(
                $"SELECT count(*) FROM wecan.{table} WHERE user_id = $1", userId));
        }

        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.Deleted));
        Assert.Contains(api.Registration.Sender.DeletionNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase)
            && notice.Notice == DeletionNotice.Completed);

        // The username is held for 90 days; the address is free for a new sign-up.
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.username_holds WHERE username = $1 AND release_at = $2",
            username, AccountDeletionRules.UsernameReleaseAt(now)));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.users WHERE normalized_email = upper($1)", email));

        // The old password signs in to nothing, and the deleted row cannot be changed again.
        using var browser = api.Browser();
        using var gone = await SignInApi.SignInAsync(browser, email);
        Assert.Equal(HttpStatusCode.OK, gone.StatusCode);
        Assert.DoesNotContain("This account will be deleted", await gone.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => api.Registration.ExecuteAsync(
            "UPDATE wecan.users SET status = 1 WHERE id = $1", userId));

        // A second run finds nothing more to do for this account.
        await CompleteDueAsync(api.Registration);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.Deleted));
    }

    [Fact]
    public async Task AppleAccessIsRevokedWithTheTokenKeptAtSignInAsync()
    {
        await using var api = new AppleSignInApi();
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);

        // The token is kept encrypted, never as Apple sent it.
        using var browser = api.Browser();
        using var signedIn = await api.SignInAsync(browser, person, Scope);
        var issued = api.Apple.RefreshTokens[person.Subject];
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.apple_refresh_tokens WHERE provider_key = $1", person.Subject));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.apple_refresh_tokens WHERE position(convert_to($1, 'UTF8') IN token_ciphertext) > 0",
            issued));
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(signedIn)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        using var client = Client(api.Registration, await RegistrationApi.ReadObjectAsync(redeemed));

        using var response = await RequestAsync(client);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("revoked", (await RegistrationApi.ReadObjectAsync(response))["appleAccess"]!.GetValue<string>());
        Assert.Contains(api.Apple.Revoked, revoked => revoked.Token == issued && revoked.Hint == "refresh_token");
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.apple_refresh_tokens WHERE provider_key = $1", person.Subject));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, AccountEvents.AppleAccessRevoked));
    }

    [Fact]
    public async Task AnAppleOutageNeverStopsTheDeletionAsync()
    {
        await using var api = new AppleSignInApi();
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        using var browser = api.Browser();
        using var signedIn = await api.SignInAsync(browser, person, Scope);
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(signedIn)["code"]);
        using var client = Client(api.Registration, await RegistrationApi.ReadObjectAsync(redeemed));
        api.Apple.RevocationFails = true;

        using var response = await RequestAsync(client);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("not_revoked",
            (await RegistrationApi.ReadObjectAsync(response))["appleAccess"]!.GetValue<string>());
        Assert.Equal(4, await StatusAsync(api.Registration, userId));

        // Signing in with Apple offers the same choice as a password does.
        using var again = api.Browser();
        using var choice = await api.SignInAsync(again, person);
        await ChoiceAsync(choice);

        // The job removes the kept token with the account.
        api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        await CompleteDueAsync(api.Registration);
        Assert.Equal(5, await StatusAsync(api.Registration, userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.apple_refresh_tokens WHERE provider_key = $1", person.Subject));
    }
}
