using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CheckNewUsername: whether a signed-in person could take a username, by the rules of the change.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CheckNewUsernameTests
{
    private static Task<HttpResponseMessage> CheckAsync(HttpClient client, string query) =>
        client.GetAsync(new Uri($"{Route}/username-availability{query}", UriKind.Relative));

    private static async Task<bool> IsAvailableAsync(HttpClient client, string username)
    {
        using var response = await CheckAsync(client, $"?username={username}");
        var answer = await OkAsync(response);
        Assert.True(response.Headers.CacheControl?.NoStore);
        // Neither the holder nor the reason is part of the answer.
        Assert.Equal(["available", "username"], answer.Select(member => member.Key).Order(StringComparer.Ordinal));
        Assert.Equal(username.ToLowerInvariant(), answer["username"]!.GetValue<string>());
        return answer["available"]!.GetValue<bool>();
    }

    private static async Task RefusedAsync(HttpClient client, string query, string code)
    {
        using var response = await CheckAsync(client, query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await RegistrationApi.ReadObjectAsync(response))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (other, _, otherId) = await SignedInAsync(api);
        var (client, _, userId) = await SignedInAsync(api);
        using (other)
        using (client)
        {
            var own = await CurrentUsernameAsync(api.Registration, userId);
            var theirs = await CurrentUsernameAsync(api.Registration, otherId);
            var wanted = RegistrationCompletionApi.NewUsername();

            // Letter case is ignored. The person's own name can be saved again, so it counts as free.
            Assert.True(await IsAvailableAsync(client, wanted.ToUpperInvariant()));
            Assert.True(await IsAvailableAsync(client, own));
            Assert.False(await IsAvailableAsync(client, theirs.ToUpperInvariant()));

            // Asking reserves nothing and changes nothing.
            Assert.True(await IsAvailableAsync(other, wanted));
            Assert.Equal(own, await CurrentUsernameAsync(api.Registration, userId));

            // After a change the old name is held from everyone, the person included. The wait does not hide the answer.
            using var changed = await UsernameAsync(client, wanted);
            await OkAsync(changed);
            Assert.False(await IsAvailableAsync(client, own));
            Assert.False(await IsAvailableAsync(other, own));
            Assert.True(await IsAvailableAsync(client, RegistrationCompletionApi.NewUsername()));
        }
    }

    [Fact]
    public async Task ANameThatStaffRefusedIsNotAllowedAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await SignedInAsync(api);
        using (client)
        {
            var refused = RegistrationCompletionApi.NewUsername();
            var placeholder = await CurrentUsernameAsync(api.Registration, userId);
            await api.Registration.ExecuteAsync("""
                INSERT INTO wecan.name_requirements (id, user_id, name_kind, refused_name, required_at)
                VALUES (gen_random_uuid(), $1, 2, $2, now())
                """, userId, refused);

            // Neither the refused name nor the placeholder that staff left behind is an answer to them.
            await RefusedAsync(client, $"?username={refused}", "name_not_allowed");
            await RefusedAsync(client, $"?username={placeholder}", "name_not_allowed");
            Assert.True(await IsAvailableAsync(client, RegistrationCompletionApi.NewUsername()));
        }
    }

    [Fact]
    public async Task EachAccountHasItsOwnLimitAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await SignedInAsync(api);
        var (other, _, _) = await SignedInAsync(api);
        using (client)
        using (other)
        {
            for (var count = 0; count < 60; count++)
            {
                using var answered = await CheckAsync(client, "?username=ab");
                Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
            }

            using var limited = await CheckAsync(client, "?username=ab");
            Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
            Assert.NotNull(limited.Headers.RetryAfter);
            Assert.Equal("rate_limited", (await RegistrationApi.ReadObjectAsync(limited))["code"]!.GetValue<string>());

            // Another account can still ask, and the person can still read and change their names.
            Assert.True(await IsAvailableAsync(other, RegistrationCompletionApi.NewUsername()));
            using var names = await ReadAsync(client);
            await OkAsync(names);
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var free = RegistrationCompletionApi.NewUsername();

        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await CheckAsync(anonymous, $"?username={free}");
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);

        var (reader, _, _) = await SignedInAsync(api, "profile:read offline_access");
        using (reader)
        {
            using var unscoped = await CheckAsync(reader, $"?username={free}");
            Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);
        }

        var (client, _, userId) = await SignedInAsync(api);
        using (client)
        {
            // Broken rules, reserved names, and names of the team, as at sign-up.
            foreach (var query in new[] { "", "?username=", "?username=ab", "?username=a..b", "?username=Admin",
                         $"?username={free}&username={free}", $"?username={free}&userId={userId}" })
            {
                await RefusedAsync(client, query, "invalid_input");
            }

            await RefusedAsync(client, "?username=official.support", "name_not_allowed");

            await api.Registration.ExecuteAsync(
                "UPDATE wecan.users SET status = 3, deactivated_at = now() WHERE id = $1", userId);
            using var deactivated = await CheckAsync(client, $"?username={free}");
            Assert.Equal(HttpStatusCode.Forbidden, deactivated.StatusCode);
        }
    }
}
