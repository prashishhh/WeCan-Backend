using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The group chat of an activity.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ActivityChatTests
{
    [Fact]
    public async Task ABlockHidesTheMessagesOfTheTwoAndNobodyElsesAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await JoinedAsync(chandra.Client, id);
        var chat = await ChatOfAsync(asha.Client, id);
        var first = await ChatApi.WrittenAsync(bikash.Client, chat, "Hello from Bikash");
        Assert.NotNull(first["senderName"]);
        await DoneAsync(ChatApi.ReadToAsync(chandra.Client, chat, 1));
        await DoneAsync(BlockAsync(chandra.Client, bikash.Id));
        await ChatApi.WrittenAsync(bikash.Client, chat, "Second from Bikash");

        Assert.Empty(await ChatApi.TextsAsync(chandra.Client, chat));
        var seen = await ChatApi.ChatAsync(chandra.Client, chat);
        Assert.Null(seen["lastMessage"]);
        Assert.Equal(0, seen["unreadCount"]!.GetValue<long>());
        Assert.Equal(2, (await ChatApi.TextsAsync(asha.Client, chat)).Count);
        await people.DispatchAsync();
        Assert.DoesNotContain(await ItemsAsync(NotificationsAsync(chandra.Client)),
            item => item!["type"]!.GetValue<string>() == "message_received");

        // A later message of somebody else is still told.
        await ChatApi.WrittenAsync(asha.Client, chat, "Third from Asha");
        await people.DispatchAsync();
        Assert.Contains(await ItemsAsync(NotificationsAsync(chandra.Client)),
            item => item!["type"]!.GetValue<string>() == "message_received");
        Assert.Equal(["Third from Asha"], await ChatApi.TextsAsync(chandra.Client, chat));
        Assert.Equal(1, (await ChatApi.ChatAsync(chandra.Client, chat))["unreadCount"]!.GetValue<long>());
        Assert.Equal(["Second from Bikash", "Hello from Bikash"],
            (await ChatApi.TextsAsync(bikash.Client, chat)).Where(text => text!.Contains("Bikash")).OrderDescending());
    }

    [Fact]
    public async Task OutsidersNeverReachItAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var chat = await ChatOfAsync(asha.Client, id);
        await NotFoundAsync(ChatApi.GetAsync(bikash.Client, chat));
        await NotFoundAsync(ChatApi.MessagesAsync(bikash.Client, chat));
        await NotFoundAsync(ChatApi.WriteAsync(bikash.Client, chat, "Let me in"));
    }
}
