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
