using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListBlocks: the caller's own list in pages, never who blocked the caller.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListBlocksTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            using var none = await ListAsync(client);
            var empty = await OkAsync(none);
            Assert.Empty(empty["items"]!.AsArray());
            Assert.Null(empty["nextCursor"]);

            var others = new List<Guid>();
            for (var i = 0; i < 3; i++)
            {
                var (_, otherId) = await api.RegisterAsync();
                others.Insert(0, otherId);
                await DoneAsync(BlockAsync(client, otherId));
                // Two blocks share a time, so the identifier has to separate them.
                api.Registration.Clock.Advance(TimeSpan.FromSeconds(i));
            }

            // A suspended person looks the same as before, because the list tells nothing about an account.
            await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", others[0]);

            var seen = new List<Guid>();
            string? cursor = null;
            do
            {
                using var response = await ListAsync(client, "?limit=1" + (cursor is null ? "" : "&cursor=" + cursor));
                var page = await OkAsync(response);
                var person = Assert.Single(page["items"]!.AsArray())!;
                Assert.Equal(await CurrentUsernameAsync(api.Registration, person["userId"]!.GetValue<Guid>()),
                    person["username"]!.GetValue<string>());
                Assert.False(string.IsNullOrEmpty(person["displayName"]!.GetValue<string>()));
                Assert.Equal(["userId", "displayName", "username", "blockedAt"],
                    person.AsObject().Select(member => member.Key));
                seen.Add(person["userId"]!.GetValue<Guid>());
                cursor = page["nextCursor"]?.GetValue<string>();
            }
            while (cursor is not null && seen.Count < 10);

            Assert.Equal(3, seen.Count);
            Assert.Equal(others.Order(), seen.Order());
            Assert.Equal(others[0], seen[0]);
            Assert.NotEqual(userId, seen[0]);
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => ListAsync(client));

        var (asha, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        var (bikash, _, bikashId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (asha)
        using (bikash)
        {
            // The blocked person's own list stays empty, and a cursor made from another list gives nothing of it.
            await DoneAsync(BlockAsync(asha, bikashId));
            var (_, thirdId) = await api.RegisterAsync();
            await DoneAsync(BlockAsync(asha, thirdId));
            using var full = await ListAsync(asha, "?limit=1");
            var cursor = (await OkAsync(full))["nextCursor"]!.GetValue<string>();
            foreach (var query in new[] { "", "?cursor=" + cursor })
            {
                using var empty = await ListAsync(bikash, query);
                Assert.Empty((await OkAsync(empty))["items"]!.AsArray());
            }

            foreach (var query in new[] { "?limit=0", "?limit=51", "?limit=many", "?cursor=made-up" })
            {
                using var refused = await ListAsync(asha, query);
                await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            }
        }
    }
}
