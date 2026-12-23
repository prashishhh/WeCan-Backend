using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// ReceiveAppleNotification: Apple's server-to-server notifications, accepted only when Apple signed them for WeCan,
/// sign out, unlink or schedule deletion of the account linked to the Apple ID.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ReceiveAppleNotificationTests
{
    private const string Route = "/api/v1/apple/notifications";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new AppleSignInApi();
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        var tokens = await SignInAsync(api, person);

        using var response = await PostAsync(api, api.Apple.Notification("consent-revoked", person.Subject));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.apple_refresh_tokens WHERE provider_key = $1", person.Subject));
        Assert.Equal(1, await EventsAsync(api, userId, AccountEvents.AppleConsentRevoked));
        using var refreshed = await SignInApi.RefreshAsync(api.Browser(), tokens["refresh_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, refreshed.StatusCode);

        // The link stays: signing in with Apple again works.
        await SignInAsync(api, person);

        // The same notification again changes nothing more than another sign-out.
        using var again = await PostAsync(api, api.Apple.Notification("consent-revoked", person.Subject,
            eventsAsString: false));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new AppleSignInApi();
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        await SignInAsync(api, person);
        using var otherKey = RSA.Create(2048);
        var now = api.Registration.Clock.GetUtcNow();

        var refused = new[]
        {
            // Signed by someone other than Apple, or for another app.
            api.Apple.Notification("account-delete", person.Subject, signer: otherKey),
            api.Apple.Notification("account-delete", person.Subject, audience: "com.example.other"),
            // Too old, or from the future.
            api.Apple.Notification("account-delete", person.Subject, issuedAt: now.AddDays(-2)),
            api.Apple.Notification("account-delete", person.Subject, issuedAt: now.AddHours(1)),
            // Not a token at all.
            "not-a-token"
        };
        foreach (var payload in refused)
        {
            using var response = await PostAsync(api, payload);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using var empty = await api.Registration.Host.CreateClient().PostAsync(new Uri(Route, UriKind.Relative),
            new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        // Nothing changed.
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));

        // Without Apple sign-in the route does not exist.
        await using var withoutApple = new SignInApi();
        using var missing = await withoutApple.Registration.Host.CreateClient().PostAsync(
            new Uri(Route, UriKind.Relative),
            new StringContent(new JsonObject { ["payload"] = "x" }.ToJsonString(), System.Text.Encoding.UTF8,
                "application/json"));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task ADeletedAppleIdIsUnlinkedFromAnAccountWithAPasswordAsync()
    {
        await using var api = new AppleSignInApi();
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        await api.Registration.ExecuteAsync(
            "UPDATE wecan.users SET password_hash = 'AQAAAAIAAYagAAAAEtest' WHERE id = $1", userId);

        using var response = await PostAsync(api, api.Apple.Notification("account-delete", person.Subject));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE user_id = $1", userId));
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Equal(1, await EventsAsync(api, userId, AccountEvents.AppleIdDeleted));
        Assert.Contains(api.Registration.Sender.SignInMethodChanges, change =>
            string.Equals(change.Email, person.Email, StringComparison.OrdinalIgnoreCase) && change.Provider == "Apple"
            && !change.Linked);
    }

    [Fact]
    public async Task ADeletedAppleIdThatWasTheOnlyWayInSchedulesDeletionAsync()
    {
        await using var api = new AppleSignInApi();
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        var now = api.Registration.Clock.GetUtcNow();

        // Apple's documented name and the one seen in deliveries both count.
        using var response = await PostAsync(api, api.Apple.Notification("account-deleted", person.Subject));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.users WHERE id = $1 AND status = 4 AND deletion_due_at = $2
            """, userId, AccountDeletionRules.DueAt(now)));
        Assert.Equal(1, await EventsAsync(api, userId, AccountEvents.DeletionRequested));
        Assert.Contains(api.Registration.Sender.DeletionNotices, notice =>
            string.Equals(notice.Email, person.Email, StringComparison.OrdinalIgnoreCase)
            && notice.Notice == DeletionNotice.AppleIdDeleted);

        // A repeat delivery schedules nothing new.
        using var again = await PostAsync(api, api.Apple.Notification("account-delete", person.Subject));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(1, await EventsAsync(api, userId, AccountEvents.DeletionRequested));
    }

    [Fact]
    public async Task ADeletedAppleIdOfADeactivatedAccountSchedulesDeletionAsync()
    {
        await using var api = new AppleSignInApi();
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        await api.Registration.ExecuteAsync(
            "UPDATE wecan.users SET status = 3, deactivated_at = now() WHERE id = $1", userId);
        var now = api.Registration.Clock.GetUtcNow();

        using var response = await PostAsync(api, api.Apple.Notification("account-delete", person.Subject));

        // Deactivation only hides the account; Apple's deletion still starts the 30 days, and the deactivation ends.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.users
            WHERE id = $1 AND status = 4 AND deactivated_at IS NULL AND deletion_due_at = $2
            """, userId, AccountDeletionRules.DueAt(now)));
        Assert.Equal(1, await EventsAsync(api, userId, AccountEvents.DeletionRequested));
    }

    [Fact]
    public async Task TheAppsBundleIdentifierIsAcceptedWhenConfiguredAsync()
    {
        await using var api = new AppleSignInApi(("Apple:AppBundleId", "com.wecan.app"));
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        await SignInAsync(api, person);

        using var response = await PostAsync(api, api.Apple.Notification("consent-revoked", person.Subject,
            audience: "com.wecan.app"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await EventsAsync(api, userId, AccountEvents.AppleConsentRevoked));
    }

    [Fact]
    public async Task AnUnlinkedOrUninterestingNotificationChangesNothingAsync()
    {
        await using var api = new AppleSignInApi();
        var person = AppleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);

        foreach (var payload in new[]
                 {
                     api.Apple.Notification("account-delete", "000000.unknown.0000"),
                     api.Apple.Notification("email-disabled", person.Subject),
                     api.Apple.Notification("something-new", person.Subject)
                 })
        {
            using var response = await PostAsync(api, payload);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));
    }

    private static async Task<HttpResponseMessage> PostAsync(AppleSignInApi api, string payload)
    {
        using var client = api.Registration.Host.CreateClient();
        return await client.PostAsync(new Uri(Route, UriKind.Relative), new StringContent(
            new JsonObject { ["payload"] = payload }.ToJsonString(), System.Text.Encoding.UTF8, "application/json"));
    }

    private static async Task<JsonObject> SignInAsync(AppleSignInApi api, FakeApple.Person person)
    {
        using var browser = api.Browser();
        using var signedIn = await api.SignInAsync(browser, person);
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(signedIn)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        return await RegistrationApi.ReadObjectAsync(redeemed);
    }

    private static Task<long> EventsAsync(AppleSignInApi api, Guid userId, string type) =>
        api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2", userId, type);
}
