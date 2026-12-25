using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>MarkConversationRead, with the one notification a chat has until it is read.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class MarkConversationReadTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        for (var i = 0; i < 3; i++)
        {
            await WrittenAsync(asha.Client, chat, "Hi");
        }

        await people.DispatchAsync();
        var notification = Assert.Single(await MessageNotificationsAsync(bikash));
        Assert.Equal(chat, notification["subjectId"]!.GetValue<Guid>());
        Assert.Equal(asha.Id, notification["actor"]!["userId"]!.GetValue<Guid>());
        Assert.Empty(await MessageNotificationsAsync(asha));

        // Reading a part leaves the rest unread, and an earlier place never brings messages back.
        await DoneAsync(ReadToAsync(bikash.Client, chat, 2));
        await DoneAsync(ReadToAsync(bikash.Client, chat, 1));
        Assert.Equal(1, await UnreadAsync(bikash, chat));
        await people.DispatchAsync();
        Assert.Single(await MessageNotificationsAsync(bikash));

        await DoneAsync(ReadToAsync(bikash.Client, chat, 99));
        Assert.Equal(0, await UnreadAsync(bikash, chat));
        await people.DispatchAsync();
        Assert.Empty(await MessageNotificationsAsync(bikash));

        // The next message is unread again, also after a place past the end, and answering reads the chat.
        await WrittenAsync(asha.Client, chat, "Again");
        Assert.Equal(1, await UnreadAsync(bikash, chat));
        await people.DispatchAsync();
        Assert.Single(await MessageNotificationsAsync(bikash));
        await WrittenAsync(bikash.Client, chat, "Here");
        Assert.Equal(0, await UnreadAsync(bikash, chat));
        await people.DispatchAsync();
        Assert.Empty(await MessageNotificationsAsync(bikash));
        Assert.Single(await MessageNotificationsAsync(asha));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = People();
        await AssertClosedAsync(people.Api, client => ReadToAsync(client, Guid.NewGuid(), 1), ChatScope);

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await WrittenAsync(asha.Client, chat, "Hi");
        using var foreign = await ReadToAsync(stranger.Client, chat, 1);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "not_found");
        using var wrong = await ReadToAsync(bikash.Client, chat, 0);
        await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Equal(1, await UnreadAsync(bikash, chat));
    }

    private static async Task<int> UnreadAsync(Member member, Guid chat) =>
        (await ChatAsync(member.Client, chat))["unreadCount"]!.GetValue<int>();

    private static async Task<System.Text.Json.Nodes.JsonNode[]> MessageNotificationsAsync(Member member) =>
        [.. (await ItemsAsync(NotificationsAsync(member.Client)))
            .Where(item => item!["type"]!.GetValue<string>() == "message_received").Select(item => item!)];
}
