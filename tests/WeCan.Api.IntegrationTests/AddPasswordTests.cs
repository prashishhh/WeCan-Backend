using System.Net;
using System.Net.Http.Json;
using WeCan.Domain.Features.Login;
using Xunit;
using static WeCan.Api.IntegrationTests.ProviderLinkApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// AddPassword: a first password on an account made with Google, only from a session that signed in moments ago, so
/// the account can also sign in with its email address and then remove Google.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AddPasswordTests
{
    private const string PasswordRoute = Route + "/password";

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, string password) =>
        client.PostAsJsonAsync(new Uri(PasswordRoute, UriKind.Relative), new { password });

    private static Task<long> AddedAsync(RegistrationApi api, Guid userId) => api.CountAsync(
        "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
        userId, LoginEvents.PasswordAdded);

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new GoogleSignInApi();
        var person = GoogleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        using var client = await GoogleManagerAsync(api, person);
        var stamp = await api.Registration.ScalarAsync<string>(
            "SELECT security_stamp FROM wecan.users WHERE id = $1", userId);

        using var response = await AddAsync(client, RegistrationCompletionApi.StrongPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1, await AddedAsync(api.Registration, userId));
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.users WHERE id = $1 AND password_hash IS NOT NULL AND security_stamp <> $2",
            userId, stamp));
        Assert.Contains(api.Registration.Sender.PasswordAdded, notice =>
            string.Equals(notice.Email, person.Email, StringComparison.OrdinalIgnoreCase));

        // The device stays signed in, and the list shows the password.
        using var methods = await client.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, methods.StatusCode);
        Assert.True((await RegistrationApi.ReadObjectAsync(methods))["password"]!.GetValue<bool>());

        // The email address and the new password now sign in.
        using var withPassword = await ManagerAsync(api, person.Email!);

        // And Google can be removed, since the password remains.
        using var unlinked = await client.DeleteAsync(new Uri(Route + "/google", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NoContent, unlinked.StatusCode);

        // A second password is refused: a password is changed by a reset.
        using var again = await AddAsync(client, "another long passphrase for wecan");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("password_already_set", await CodeAsync(again));
        Assert.Equal(1, await AddedAsync(api.Registration, userId));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new GoogleSignInApi();
        var person = GoogleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);

        // No token, or a WeCan token without the scope.
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await AddAsync(anonymous, RegistrationCompletionApi.StrongPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var reader = await GoogleManagerAsync(api, person, "profile:read offline_access");
        using var unscoped = await AddAsync(reader, RegistrationCompletionApi.StrongPassword);
        Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);

        // Passwords that break the sign-up rules.
        using var manager = await GoogleManagerAsync(api, person);
        using var shortOne = await AddAsync(manager, "too short");
        Assert.Equal(HttpStatusCode.BadRequest, shortOne.StatusCode);
        Assert.Equal("password_too_short", await CodeAsync(shortOne));
        using var longOne = await AddAsync(manager, new string('x', 129));
        Assert.Equal("password_too_long", await CodeAsync(longOne));
        using var empty = await AddAsync(manager, "");
        Assert.Equal("password_too_short", await CodeAsync(empty));

        // A session that signed in more than ten minutes ago must sign in again first, although its access token is
        // still valid.
        api.Registration.Clock.Advance(SignInMethodRules.RecentSignIn + TimeSpan.FromSeconds(1));
        using var fresh = await GoogleManagerAsync(api, person);
        api.Registration.Clock.Advance(SignInMethodRules.RecentSignIn + TimeSpan.FromSeconds(1));
        using var stale = await AddAsync(fresh, RegistrationCompletionApi.StrongPassword);
        Assert.Equal(HttpStatusCode.Forbidden, stale.StatusCode);
        Assert.Equal("recent_sign_in_required", await CodeAsync(stale));

        // An account with no email address or phone number could never use a password.
        using var noContact = await GoogleManagerAsync(api, person);
        await api.Registration.ExecuteAsync("""
            UPDATE wecan.users SET email = NULL, normalized_email = NULL, email_confirmed = false WHERE id = $1
            """, userId);
        using var unusable = await AddAsync(noContact, RegistrationCompletionApi.StrongPassword);
        Assert.Equal(HttpStatusCode.Conflict, unusable.StatusCode);
        Assert.Equal("sign_in_contact_required", await CodeAsync(unusable));

        // A suspended account cannot add one.
        await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", userId);
        using var suspended = await AddAsync(noContact, RegistrationCompletionApi.StrongPassword);
        Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);

        // Nothing was added and no notice was sent.
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.users WHERE id = $1 AND password_hash IS NOT NULL", userId));
        Assert.Equal(0, await AddedAsync(api.Registration, userId));
        Assert.Empty(api.Registration.Sender.PasswordAdded);
    }

    [Fact]
    public async Task TwoRequestsAtOnceAddOnePasswordAsync()
    {
        await using var api = new GoogleSignInApi();
        var person = GoogleSignInApi.NewPerson();
        var userId = await api.SignUpAsync(person);
        using var client = await GoogleManagerAsync(api, person);

        var answers = await Task.WhenAll(AddAsync(client, RegistrationCompletionApi.StrongPassword),
            AddAsync(client, "another long passphrase for wecan"));

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(1, await AddedAsync(api.Registration, userId));
        foreach (var answer in answers)
        {
            answer.Dispose();
        }
    }

    [Fact]
    public async Task APasswordAccountIsToldToUseAResetAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, userId) = await PasswordAccountAsync(api);
        using var client = await ManagerAsync(api, email);

        using var response = await AddAsync(client, "another long passphrase for wecan");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("password_already_set", await CodeAsync(response));
        Assert.Equal(0, await AddedAsync(api.Registration, userId));
    }
}
