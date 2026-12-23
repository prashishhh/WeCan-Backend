using System.Net;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.GoogleSignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// What a Google identity leads to at the authorization request: sign-up without a password, sign-in of the linked
/// account, refusal of an address another account holds, and the single use of every ticket.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GoogleAccountTests
{
    [Fact]
    public async Task ANewPersonSignsUpWithoutAPasswordAndThenSignsInWithGoogleAsync()
    {
        await using var api = new GoogleSignInApi();
        var person = NewPerson();
        var username = RegistrationCompletionApi.NewUsername();

        var userId = await api.SignUpAsync(person, username);

        // The account has the verified Google address, no password and a link to the Google identity.
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.users u
            JOIN wecan.user_logins l ON l.user_id = u.id
            WHERE u.id = $1 AND u.normalized_email = upper($2) AND u.email_confirmed AND u.password_hash IS NULL
              AND l.login_provider = 'Google' AND l.provider_key = $3 AND l.provider_display_name = 'Google'
            """, userId, person.Email!, person.Subject));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE provider_key = $1", person.Subject));
        Assert.Contains(api.Registration.Sender.Welcomed, sent => sent.Username == username);

        // Signing in with Google again goes to that account, through the same device admission as a password.
        using var browser = api.Browser();
        using var signedIn = await api.SignInAsync(browser, person);
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(signedIn)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        var tokens = await RegistrationApi.ReadObjectAsync(redeemed);
        Assert.Equal(userId.ToString("D"),
            SignInApi.Segment(tokens["access_token"]!.GetValue<string>(), 1)["sub"]!.GetValue<string>());
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, LoginEvents.ExternalAuthenticated));
        Assert.Contains(api.Registration.Sender.NewDevices,
            notice => string.Equals(notice.Email, person.Email, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AGoogleSignUpRefusesAPasswordAndAnEmailSignUpStillNeedsOneAsync()
    {
        await using var api = new GoogleSignInApi();
        using var browser = api.Browser();
        using var app = api.Registration.Host.CreateClient();
        await api.StartSignUpAsync(browser, app, NewPerson());
        await FillStepsAsync(app, RegistrationCompletionApi.NewUsername());

        using var refused = await RegistrationCompletionApi.CompleteAsync(app);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("password_not_accepted", (await RegistrationApi.ReadObjectAsync(refused))["code"]!.GetValue<string>());
        using var created = await CompleteWithoutPasswordAsync(app);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        // An email sign-up without a password is refused as too short; nothing is created.
        using var email = api.Registration.Host.CreateClient();
        var username = RegistrationCompletionApi.NewUsername();
        await RegistrationCompletionApi.ReadyAsync(api.Registration, email, username);
        using var missing = await CompleteWithoutPasswordAsync(email);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("password_too_short", (await RegistrationApi.ReadObjectAsync(missing))["code"]!.GetValue<string>());
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.users WHERE username = $1", username));
    }

    [Fact]
    public async Task AnAddressAnotherAccountHoldsIsNeverLinkedAsync()
    {
        await using var api = new GoogleSignInApi();
        using var owner = api.Registration.Host.CreateClient();
        var email = RegistrationApi.NewAddress();
        var username = RegistrationCompletionApi.NewUsername();
        await RegistrationCompletionApi.ReadyAsync(api.Registration, owner, username, email);
        using var created = await RegistrationCompletionApi.CompleteAsync(owner);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var person = new FakeGoogle.Person("google-subject-" + Guid.NewGuid().ToString("N"), email.ToLowerInvariant());

        var before = await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE event_type = $1 AND user_id IS NULL",
            LoginEvents.ExternalAddressInUse);
        using var browser = api.Browser();
        using var page = await api.SignInAsync(browser, person);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("A WeCan account already uses this Google account", await page.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE provider_key = $1", person.Subject));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.registration_handoffs h JOIN wecan.pending_registrations p ON p.id = h.pending_registration_id WHERE p.provider_key = $1",
            person.Subject));
        // Events carry no identifiers; the tests that record this one share a collection and never overlap.
        Assert.Equal(before + 1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE event_type = $1 AND user_id IS NULL",
            LoginEvents.ExternalAddressInUse));

        // An address Google has not verified proves nothing: it is dropped, so it neither blocks nor joins.
        var unverified = person with { Subject = "google-subject-" + Guid.NewGuid().ToString("N"), EmailVerified = false };
        using var other = api.Browser();
        var parameters = await api.HandoffAsync(other, unverified);
        Assert.True(parameters.ContainsKey("registration_code"));
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations
            WHERE provider_key = $1 AND provider_email IS NULL AND destination IS NULL
            """, unverified.Subject));
    }

    [Fact]
    public async Task ATicketWorksOnceAndOnlyForItsOwnRequestAsync()
    {
        await using var api = new GoogleSignInApi();
        using var browser = api.Browser();
        var person = NewPerson();
        using var callback = await api.ReturnFromGoogleAsync(browser, person);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        var cookie = callback.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("__Host-wecan-external=",
            StringComparison.Ordinal)).Split(';')[0];

        // Presented with another request, the ticket leads nowhere and is ended.
        using var foreign = await browser.GetAsync(TokenServerHost.AuthorizeUri(("state", "another-state")));
        Assert.Equal(HttpStatusCode.OK, foreign.StatusCode);
        Assert.Contains("Continue with Google", await foreign.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.external_sign_in_tickets WHERE provider_key = $1 AND used_at IS NOT NULL",
            person.Subject));

        // Replaying the cookie at the right request also leads nowhere, and no draft was ever started.
        using var replay = new HttpRequestMessage(HttpMethod.Get, callback.Headers.Location);
        replay.Headers.Add("Cookie", cookie);
        using var other = api.Browser();
        using var replayed = await other.SendAsync(replay);
        Assert.Equal(HttpStatusCode.OK, replayed.StatusCode);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE provider_key = $1", person.Subject));

        // A ticket that waited past its five minutes is refused too.
        var late = NewPerson();
        using var lateBrowser = api.Browser();
        using var lateCallback = await api.ReturnFromGoogleAsync(lateBrowser, late);
        api.Registration.Clock.Advance(TimeSpan.FromMinutes(5));
        using var expired = await lateBrowser.GetAsync(lateCallback.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, expired.StatusCode);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE provider_key = $1", late.Subject));
    }

    [Fact]
    public async Task ASuspendedAccountCannotSignInWithGoogleAsync()
    {
        await using var api = new GoogleSignInApi();
        var person = NewPerson();
        var userId = await api.SignUpAsync(person);
        await RegistrationCompletionApi.OwnerExecuteAsync($"UPDATE wecan.users SET status = 2 WHERE id = '{userId:D}'");

        using var browser = api.Browser();
        using var refused = await api.SignInAsync(browser, person);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1", userId));
    }

    [Fact]
    public async Task ReturningBeforeCompletionResumesTheSameDraftAsync()
    {
        await using var api = new GoogleSignInApi();
        var person = NewPerson();
        using var first = api.Browser();
        using var second = api.Browser();

        // Two sign-ins of one new person at once still make one draft; each gets its own code.
        var handoffs = await Task.WhenAll(api.HandoffAsync(first, person), api.HandoffAsync(second, person));

        Assert.NotEqual(handoffs[0]["registration_code"], handoffs[1]["registration_code"]);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE provider_key = $1", person.Subject));
        Assert.Equal(2, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.registration_handoffs h
            JOIN wecan.pending_registrations p ON p.id = h.pending_registration_id WHERE p.provider_key = $1
            """, person.Subject));

        // After the draft expires, a new one replaces it.
        api.Registration.Clock.Advance(TimeSpan.FromHours(24));
        using var later = api.Browser();
        await api.HandoffAsync(later, person);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations WHERE provider_key = $1 AND created_at = $2
            """, person.Subject, api.Registration.Clock.GetUtcNow()));
    }
}
