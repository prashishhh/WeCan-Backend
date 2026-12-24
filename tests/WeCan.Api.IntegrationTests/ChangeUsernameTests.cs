using System.Net;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// ChangeUsername: the caller's own username, once every 30 days, with the old name held from everyone for 30 days.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ChangeUsernameTests
{
    private static Task<long> ChangesAsync(RegistrationApi api, Guid userId) => api.CountAsync(
        "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
        userId, AccountEvents.UsernameChanged);

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, email, userId) = await SignedInAsync(api);
        using (client)
        {
            var old = await CurrentUsernameAsync(api.Registration, userId);
            var wanted = RegistrationCompletionApi.NewUsername();
            var now = api.Registration.Clock.GetUtcNow();

            // Letter case is ignored: the name is stored in lowercase.
            using var response = await UsernameAsync(client, wanted.ToUpperInvariant());

            var body = await OkAsync(response);
            Assert.Equal(wanted, body["username"]!.GetValue<string>());
            Assert.Equal(now + NameChangeRules.UsernameCooldown, body["nextChangeAt"]!.GetValue<DateTimeOffset>());
            Assert.Equal(1, await api.Registration.CountAsync("""
                SELECT count(*) FROM wecan.users
                WHERE id = $1 AND username = $2 AND normalized_username = upper($2) AND username_changed_at = $3
                """, userId, wanted, now));
            Assert.Equal(1, await ChangesAsync(api.Registration, userId));

            // The old name is held for 30 days, so a new sign-up cannot take it.
            Assert.Equal(1, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.username_holds WHERE username = $1 AND release_at = $2",
                old, NameChangeRules.RenamedUsernameReleaseAt(now)));
            Assert.Equal(HttpStatusCode.Conflict, await SignUpChoosesAsync(api.Registration, old));

            // A change of letter case alone is no change and starts no new wait.
            using var same = await UsernameAsync(client, wanted.ToUpperInvariant());
            Assert.Equal(now + NameChangeRules.UsernameCooldown,
                (await OkAsync(same))["nextChangeAt"]!.GetValue<DateTimeOffset>());
            Assert.Equal(1, await ChangesAsync(api.Registration, userId));

            // Sign-in uses the email address, so it is unaffected.
            using var browser = api.Browser();
            await SignInApi.TokensAsync(browser, email);

            // After 30 days the name may change again, and the first one is free for anyone.
            api.Registration.Clock.Advance(NameChangeRules.UsernameCooldown);
            using var renewed = await ClientAsync(api, email);
            using var later = await UsernameAsync(renewed, old);
            Assert.Equal(old, (await OkAsync(later))["username"]!.GetValue<string>());
            Assert.Equal(2, await ChangesAsync(api.Registration, userId));
        }
    }

    [Fact]
    public async Task TwoAccountsAskingForOneNameAtOnceGiveItToOneAsync()
    {
        await using var api = new SignInApi();
        var (first, _, firstId) = await SignedInAsync(api);
        var (second, _, secondId) = await SignedInAsync(api);
        using (first)
        using (second)
        {
            var wanted = RegistrationCompletionApi.NewUsername();

            var answers = await Task.WhenAll(UsernameAsync(first, wanted), UsernameAsync(second, wanted));

            Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
            Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal(1, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.users WHERE id = ANY($1) AND username = $2",
                new[] { firstId, secondId }, wanted));
            foreach (var answer in answers)
            {
                answer.Dispose();
            }
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();

        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await UsernameAsync(anonymous, RegistrationCompletionApi.NewUsername());
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);

        var (reader, _, readerId) = await SignedInAsync(api, "profile:read offline_access");
        using (reader)
        {
            using var unscoped = await UsernameAsync(reader, RegistrationCompletionApi.NewUsername());
            Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);
            Assert.Equal(0, await ChangesAsync(api.Registration, readerId));
        }

        var (other, _, otherId) = await SignedInAsync(api);
        var (client, email, userId) = await SignedInAsync(api);
        using (other)
        using (client)
        {
            var original = await CurrentUsernameAsync(api.Registration, userId);

            // Broken rules and reserved names.
            foreach (var invalid in new[] { "ab", ".alice", "alice..smith", "alice.", new string('a', 31), "Admin",
                         "wecan", "ali ce", "аlice" })
            {
                using var refused = await UsernameAsync(client, invalid);
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                Assert.Equal("invalid_username",
                    (await RegistrationApi.ReadObjectAsync(refused))["code"]!.GetValue<string>());
            }

            // Another account's name, in any letter case.
            var othersName = await CurrentUsernameAsync(api.Registration, otherId);
            using var used = await UsernameAsync(client, othersName.ToUpperInvariant());
            Assert.Equal(HttpStatusCode.Conflict, used.StatusCode);
            Assert.Equal("username_unavailable",
                (await RegistrationApi.ReadObjectAsync(used))["code"]!.GetValue<string>());

            // A name another account gave up less than 30 days ago.
            var given = RegistrationCompletionApi.NewUsername();
            using var renamed = await UsernameAsync(other, given);
            await OkAsync(renamed);
            using var held = await UsernameAsync(client, othersName);
            Assert.Equal(HttpStatusCode.Conflict, held.StatusCode);
            Assert.Equal("username_unavailable",
                (await RegistrationApi.ReadObjectAsync(held))["code"]!.GetValue<string>());

            // A second change within 30 days.
            var now = api.Registration.Clock.GetUtcNow();
            var first = RegistrationCompletionApi.NewUsername();
            using var changed = await UsernameAsync(client, first);
            await OkAsync(changed);
            api.Registration.Clock.Advance(NameChangeRules.UsernameCooldown - TimeSpan.FromSeconds(1));
            using var renewed = await ClientAsync(api, email);
            using var again = await UsernameAsync(renewed, RegistrationCompletionApi.NewUsername());
            await AssertTooSoonAsync(again, now + NameChangeRules.UsernameCooldown);

            // A deactivated account cannot change its name.
            api.Registration.Clock.Advance(TimeSpan.FromSeconds(2));
            await api.Registration.ExecuteAsync(
                "UPDATE wecan.users SET status = 3, deactivated_at = now() WHERE id = $1", userId);
            using var deactivated = await UsernameAsync(renewed, RegistrationCompletionApi.NewUsername());
            Assert.Equal(HttpStatusCode.Forbidden, deactivated.StatusCode);

            Assert.NotEqual(original, first);
            Assert.Equal(first, await CurrentUsernameAsync(api.Registration, userId));
            Assert.Equal(1, await ChangesAsync(api.Registration, userId));
        }
    }
}
