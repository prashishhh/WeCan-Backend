using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetAccountNames: the caller's own display name and username, and when each may next change.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetAccountNamesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await SignedInAsync(api, "profile:read offline_access");
        using (client)
        {
            // A new account may change both names at once: no cooldown starts at registration.
            using var response = await ReadAsync(client);
            var body = await OkAsync(response);
            Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
            Assert.Equal(await CurrentUsernameAsync(api.Registration, userId), body["username"]!.GetValue<string>());
            Assert.False(string.IsNullOrWhiteSpace(body["displayName"]!.GetValue<string>()));
            Assert.Null(body["displayNameChangeableAt"]);
            Assert.Null(body["usernameChangeableAt"]);
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();

        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await ReadAsync(anonymous);
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);

        var (client, _, _) = await SignedInAsync(api, "account:delete offline_access");
        using (client)
        {
            using var unscoped = await ReadAsync(client);
            Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);
        }

        // A suspended account's names are not served, although its token was issued before the suspension.
        var (reader, _, suspendedId) = await SignedInAsync(api, "profile:read offline_access");
        using (reader)
        {
            await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", suspendedId);
            using var suspended = await ReadAsync(reader);
            Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);
        }
    }
}
