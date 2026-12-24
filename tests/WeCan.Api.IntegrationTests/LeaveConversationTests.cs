using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>LeaveConversation: the chat goes for one and stays readable for the other.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class LeaveConversationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var (connection, chat) = await ConnectedAsync(asha, bikash);
        await WrittenAsync(bikash.Client, chat, "Hi");
        await DoneAsync(LeaveAsync(asha.Client, chat));
        await DoneAsync(LeaveAsync(asha.Client, chat));

        Assert.Empty(await ItemsAsync(ListChatsAsync(asha.Client)));
        foreach (var call in new[] { MessagesAsync(asha.Client, chat), WriteAsync(asha.Client, chat, "Hi"),
                     ReadToAsync(asha.Client, chat, 1), ChatApi.GetAsync(asha.Client, chat) })
        {
            using var gone = await call;
            await AssertProblemAsync(gone, HttpStatusCode.NotFound, "not_found");
        }

        await AssertReadOnlyAsync(bikash.Client, chat);
        Assert.Equal(["Hi"], await TextsAsync(bikash.Client, chat));
        // Nothing waits for the person who left, and they are still connected.
        await people.DispatchAsync();
        Assert.DoesNotContain(await ItemsAsync(NotificationsAsync(asha.Client)),
            item => item!["type"]!.GetValue<string>() == "message_received");
        Assert.Single(await ItemsAsync(ConnectionsApi.ListAsync(asha.Client)));

        // Accepting the same request again does not bring them back. A new agreement does.
        using var repeated = await CloseAsync(bikash.Client, connection, "accept");
        Assert.Equal(chat, (await AccountNamesApi.OkAsync(repeated))["conversationId"]!.GetValue<Guid>());
        await AssertReadOnlyAsync(bikash.Client, chat);
        await DoneAsync(ConnectionsApi.RemoveAsync(asha.Client, connection));
        Assert.Equal(chat, await OpenAsync(asha, bikash));
        await WrittenAsync(asha.Client, chat, "Back");
        Assert.Equal(["Hi", "Back"], await TextsAsync(asha.Client, chat));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = People();
        await AssertClosedAsync(people.Api, client => LeaveAsync(client, Guid.NewGuid()), ChatScope);

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        using var foreign = await LeaveAsync(stranger.Client, chat);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "not_found");
        await WrittenAsync(asha.Client, chat, "Still open");
    }
}
