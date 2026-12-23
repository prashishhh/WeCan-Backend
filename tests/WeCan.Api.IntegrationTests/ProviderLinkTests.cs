using System.Net;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.ProviderLinkApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Linking Google to an existing password account on the sign-in page: the link is made only after that account's
/// password, in the same browser and for the same authorization request, once, within five minutes.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ProviderLinkTests
{
    [Fact]
    public async Task TheRightPasswordLinksGoogleAndGoogleThenSignsInAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, userId) = await PasswordAccountAsync(api);
        var person = new FakeGoogle.Person("google-" + Guid.NewGuid().ToString("N"), email.ToLowerInvariant());
        using var browser = api.Browser();
        var page = await OfferAsync(api, browser, person);

        // Nothing is linked until the password is entered, and the offer stores no address in the clear.
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.provider_link_offers
            WHERE provider_key = $1 AND email_lookup = upper($2) AND used_at IS NULL
              AND expires_at = created_at + interval '5 minutes'
            """, person.Subject, email));

        using var signedIn = await PasswordAsync(browser, page, email);

        // The sign-in goes on as usual, the link is made, the offer is ended and its cookie removed.
        Assert.True(SignInApi.ReturnParameters(signedIn).ContainsKey("code"));
        Assert.True(RemovesOffer(signedIn));
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.user_logins
            WHERE user_id = $1 AND login_provider = 'Google' AND provider_key = $2 AND provider_display_name = 'Google'
            """, userId, person.Subject));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.provider_link_offers WHERE provider_key = $1 AND used_at IS NOT NULL",
            person.Subject));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
            userId, LoginEvents.ProviderLinked));
        Assert.Contains(api.Registration.Sender.SignInMethodChanges, change =>
            string.Equals(change.Email, email, StringComparison.OrdinalIgnoreCase) && change.Provider == "Google"
            && change.Linked);

        // From now on Google signs in to that account directly.
        using var other = api.Browser();
        using var google = await api.SignInAsync(other, person);
        using var redeemed = await SignInApi.RedeemAsync(other, SignInApi.ReturnParameters(google)["code"]);
        var tokens = await RegistrationApi.ReadObjectAsync(redeemed);
        Assert.Equal(userId.ToString("D"),
            SignInApi.Segment(tokens["access_token"]!.GetValue<string>(), 1)["sub"]!.GetValue<string>());
    }

    [Fact]
    public async Task AWrongPasswordKeepsTheOfferForAnotherTryAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, userId) = await PasswordAccountAsync(api);
        var person = new FakeGoogle.Person("google-" + Guid.NewGuid().ToString("N"), email.ToLowerInvariant());
        using var browser = api.Browser();
        var page = await OfferAsync(api, browser, person);

        using var wrong = await PasswordAsync(browser, page, email, "not the password at all");
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.False(RemovesOffer(wrong));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.provider_link_offers WHERE provider_key = $1 AND used_at IS NOT NULL",
            person.Subject));

        using var right = await PasswordAsync(browser, await wrong.Content.ReadAsStringAsync(), email);
        Assert.True(SignInApi.ReturnParameters(right).ContainsKey("code"));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE user_id = $1 AND provider_key = $2", userId, person.Subject));
    }

    [Fact]
    public async Task AnotherAccountsPasswordLinksNothingAndEndsTheOfferAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, owner) = await PasswordAccountAsync(api);
        var (otherEmail, otherId) = await PasswordAccountAsync(api);
        var person = new FakeGoogle.Person("google-" + Guid.NewGuid().ToString("N"), email.ToLowerInvariant());
        using var browser = api.Browser();
        var page = await OfferAsync(api, browser, person);

        // The other account signs in as usual, but Google is linked to neither account.
        using var signedIn = await PasswordAsync(browser, page, otherEmail);
        Assert.True(SignInApi.ReturnParameters(signedIn).ContainsKey("code"));
        Assert.True(RemovesOffer(signedIn));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.provider_link_offers WHERE provider_key = $1 AND used_at IS NOT NULL",
            person.Subject));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id IN ($1, $2) AND event_type = $3",
            owner, otherId, LoginEvents.ProviderLinked));
    }

    [Fact]
    public async Task AnOfferWorksOnlyInItsBrowserForItsRequestOnceAndInTimeAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, userId) = await PasswordAccountAsync(api);
        var person = new FakeGoogle.Person("google-" + Guid.NewGuid().ToString("N"), email.ToLowerInvariant());

        // Another browser, without the cookie, signs in without linking.
        using var browser = api.Browser();
        var page = await OfferAsync(api, browser, person);
        using (var elsewhere = api.Browser())
        {
            using var opened = await elsewhere.GetAsync(TokenServerHost.AuthorizeUri());
            using var signedIn = await PasswordAsync(elsewhere, await opened.Content.ReadAsStringAsync(), email);
            Assert.True(SignInApi.ReturnParameters(signedIn).ContainsKey("code"));
        }

        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));

        // The same browser at another authorization request: the offer is ended, nothing linked.
        using var foreign = await browser.GetAsync(TokenServerHost.AuthorizeUri(("state", "another-state")));
        using var foreignSignIn = await PasswordAsync(browser, await foreign.Content.ReadAsStringAsync(), email);
        Assert.True(SignInApi.ReturnParameters(foreignSignIn).ContainsKey("code"));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.provider_link_offers WHERE provider_key = $1 AND used_at IS NOT NULL",
            person.Subject));

        // A used offer cannot be replayed at its own request either.
        using var replay = await PasswordAsync(browser, page, email);
        Assert.True(SignInApi.ReturnParameters(replay).ContainsKey("code"));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));

        // An offer older than five minutes links nothing.
        using var late = api.Browser();
        var latePage = await OfferAsync(api, late, person);
        api.Registration.Clock.Advance(SignInMethodRules.LinkOfferLifetime);
        using var tooLate = await PasswordAsync(late, latePage, email);
        Assert.True(SignInApi.ReturnParameters(tooLate).ContainsKey("code"));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE user_id = $1", userId));
    }

    [Fact]
    public async Task AnAccountWithGoogleAlreadyLinkedKeepsItsLinkAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, userId) = await PasswordAccountAsync(api);
        var first = new FakeGoogle.Person("google-" + Guid.NewGuid().ToString("N"), email.ToLowerInvariant());
        using (var browser = api.Browser())
        {
            using var linked = await PasswordAsync(browser, await OfferAsync(api, browser, first), email);
            Assert.True(SignInApi.ReturnParameters(linked).ContainsKey("code"));
        }

        // A second Google account with the same address cannot replace the first link.
        var second = first with { Subject = "google-" + Guid.NewGuid().ToString("N") };
        using var again = api.Browser();
        using var signedIn = await PasswordAsync(again, await OfferAsync(api, again, second), email);
        Assert.True(SignInApi.ReturnParameters(signedIn).ContainsKey("code"));
        Assert.Equal(first.Subject, await api.Registration.ScalarAsync<string>(
            "SELECT provider_key FROM wecan.user_logins WHERE user_id = $1 AND login_provider = 'Google'", userId));
    }
}
