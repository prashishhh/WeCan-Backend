using System.Net;
using Npgsql;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetConversation, with a chat that has two reasons and one that ends by itself.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetConversationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var (connection, chat) = await ConnectedAsync(asha, bikash);
        var clock = people.Api.Registration.Clock;
        clock.Advance(TimeSpan.FromSeconds(1));

        // What an accepted WE CAN NOW invitation will do in step D8: the same chat, which would close by itself.
        var closesAt = clock.GetUtcNow().AddMinutes(10);
        await using (var feature = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_CONNECTIONS")!))
        {
            await using var open = feature.CreateCommand(
                "SELECT wecan.open_private_chat($1, $2, 2::smallint, gen_random_uuid(), $3, $4)");
            foreach (object value in new object[] { asha.Id, bikash.Id, clock.GetUtcNow(), closesAt })
            {
                open.Parameters.AddWithValue(value);
            }

            Assert.Equal(chat, await open.ExecuteScalarAsync());
        }

        var both = await ChatAsync(asha.Client, chat);
        Assert.Equal(["connection", "now_invitation"], Strings(both["metThrough"]));
        Assert.Null(both["closesAt"]);
        Assert.Equal(bikash.Id, both["person"]!["userId"]!.GetValue<Guid>());

        await SafetyApi.DoneAsync(ConnectionsApi.RemoveAsync(asha.Client, connection));
        var ending = await ChatAsync(asha.Client, chat);
        Assert.True(ending["canSend"]!.GetValue<bool>());
        Assert.Equal(closesAt, ending["closesAt"]!.GetValue<DateTimeOffset>(), TimeSpan.FromMilliseconds(1));
        clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        await WrittenAsync(asha.Client, chat, "In time");
        clock.Advance(TimeSpan.FromSeconds(1));
        await AssertReadOnlyAsync(asha.Client, chat);
        Assert.Null((await ChatAsync(asha.Client, chat))["closesAt"]);
    }

    [Fact]
    public async Task ANewNameDoesNotReachSomebodyWhoWasBlockedAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await WrittenAsync(asha.Client, chat, "Hello");
        var known = (await ChatAsync(bikash.Client, chat))["person"]!;
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(asha.Client, bikash.Id));
        var username = RegistrationCompletionApi.NewUsername();
        await RenameAsync(asha.Id, "Somebody New", username);

        var seen = await ChatAsync(bikash.Client, chat);
        Assert.Equal(known["displayName"]!.GetValue<string>(), seen["person"]!["displayName"]!.GetValue<string>());
        Assert.Equal(known["username"]!.GetValue<string>(), seen["person"]!["username"]!.GetValue<string>());
        Assert.Equal(known["displayName"]!.GetValue<string>(),
            seen["lastMessage"]!["senderName"]!.GetValue<string>());
        using (var messages = await MessagesAsync(bikash.Client, chat))
        {
            Assert.DoesNotContain("Somebody New", await messages.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // The person who blocks still sees the other's present name, and everybody does after unblocking.
        await RenameAsync(bikash.Id, "Bikash Now", RegistrationCompletionApi.NewUsername());
        Assert.Equal("Bikash Now", (await ChatAsync(asha.Client, chat))["person"]!["displayName"]!.GetValue<string>());
        await SafetyApi.DoneAsync(SafetyApi.UnblockAsync(asha.Client, bikash.Id));
        Assert.Equal(username, (await ChatAsync(bikash.Client, chat))["person"]!["username"]!.GetValue<string>());

        static Task RenameAsync(Guid userId, string displayName, string username) => StaffApi.OwnerAsync("""
            WITH shown AS (UPDATE wecan.user_profiles SET display_name = $2 WHERE user_id = $1)
            UPDATE wecan.users SET username = $3, normalized_username = upper($3) WHERE id = $1
            """, userId, displayName, username);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = People();
        await AssertClosedAsync(people.Api, client => ChatApi.GetAsync(client, Guid.NewGuid()), ChatScope);

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        foreach (var unknown in new[] { chat, Guid.NewGuid() })
        {
            using var foreign = await ChatApi.GetAsync(stranger.Client, unknown);
            await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "not_found");
        }
    }
}
