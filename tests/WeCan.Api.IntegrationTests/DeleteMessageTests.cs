using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeleteMessage: gone for everyone, except for the copy that a report made before.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeleteMessageTests
{
    /// <summary>What a deleted message keeps: its place, its sender and its time.</summary>
    private static readonly string[] Kept = ["messageId", "sequence", "senderId", "senderName", "sentAt"];

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ChatApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        var clientId = Guid.NewGuid();
        await WrittenAsync(asha.Client, chat, "Before");
        var sent = await WrittenAsync(asha.Client, chat, "A mistake", clientId);
        Assert.False(sent["deleted"]!.GetValue<bool>());
        await DoneAsync(DeleteAsync(asha.Client, chat, IdOf(sent)));
        await DoneAsync(DeleteAsync(asha.Client, chat, IdOf(sent)));

        foreach (var member in new[] { asha, bikash })
        {
            var items = await ItemsAsync(MessagesAsync(member.Client, chat));
            Assert.Equal(["Before", null], items.Select(item => item!["text"]?.GetValue<string>()));
            Assert.False(items[0]!["deleted"]!.GetValue<bool>());
            Assert.True(items[1]!["deleted"]!.GetValue<bool>());
            Assert.All(Kept, field =>
                Assert.Equal(sent[field]!.ToJsonString(), items[1]![field]!.ToJsonString()));
            var last = (await ChatAsync(member.Client, chat))["lastMessage"]!;
            Assert.True(last["deleted"]!.GetValue<bool>());
            Assert.Null(last["text"]);
        }

        // The app did not hear that the message arrived and sends it once more. It does not come back.
        var again = await WrittenAsync(asha.Client, chat, "A mistake", clientId);
        Assert.Equal((IdOf(sent), true, null), (IdOf(again), again["deleted"]!.GetValue<bool>(), again["text"]));
        Assert.Equal(3, (await WrittenAsync(bikash.Client, chat, "Next"))["sequence"]!.GetValue<int>());
        Assert.Equal(0, await StaffApi.OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.messages WHERE id = $1 AND text IS NOT NULL", IdOf(sent)));
    }

    [Fact]
    public async Task ADeletedMessageIsNoLongerUnreadAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await people.DispatchAsync();
        await people.SendAlertsAsync();
        await PhoneAsync(bikash.Client, "bikash-phone");
        var first = await WrittenAsync(asha.Client, chat, "One");
        var second = await WrittenAsync(asha.Client, chat, "Two");
        await people.DispatchAsync();
        await DoneAsync(DeleteAsync(asha.Client, chat, IdOf(first)));
        await people.DispatchAsync();
        Assert.Equal(1, await UnreadAsync(bikash, chat));
        Assert.Equal(1, await people.WaitingAsync());

        // With the last unread one, the notification and the alert that waits are over too.
        await DoneAsync(DeleteAsync(asha.Client, chat, IdOf(second)));
        await people.DispatchAsync();
        Assert.Equal(0, await UnreadAsync(bikash, chat));
        Assert.DoesNotContain(await ItemsAsync(NotificationsAsync(bikash.Client)), IsAboutAMessage);
        Assert.Equal(0, await people.SendAlertsAsync());

        await WrittenAsync(asha.Client, chat, "Three");
        await people.DispatchAsync();
        Assert.Equal(1, await UnreadAsync(bikash, chat));
        Assert.Contains(await ItemsAsync(NotificationsAsync(bikash.Client)), IsAboutAMessage);
        Assert.Equal(1, await people.SendAlertsAsync());
    }

    [Fact]
    public async Task AReportMadeBeforeKeepsItsCopyAsync()
    {
        await using var people = ChatApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        var reported = IdOf(await WrittenAsync(asha.Client, chat, "Something bad"));
        var other = IdOf(await WrittenAsync(asha.Client, chat, "Something else"));
        await ModerationApi.ReportedAsync(bikash.Client, reported, targetType: "message");
        await DoneAsync(DeleteAsync(asha.Client, chat, reported));
        await DoneAsync(DeleteAsync(asha.Client, chat, other));
        Assert.Equal("Something bad", await StaffApi.OwnerScalarAsync<string>(
            "SELECT content_copy ->> 'text' FROM wecan.reports WHERE target_id = $1", reported));

        // Nothing is left of the other one to report.
        using var late = await ReportAsync(bikash.Client, other, targetType: "message");
        await AssertProblemAsync(late, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task ItWorksInAClosedChatAndAfterABlockAsync()
    {
        await using var people = ChatApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        var one = IdOf(await WrittenAsync(asha.Client, chat, "One"));
        var two = IdOf(await WrittenAsync(bikash.Client, chat, "Two"));
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        await DoneAsync(DeleteAsync(asha.Client, chat, one));
        await DoneAsync(DeleteAsync(bikash.Client, chat, two));
        Assert.Equal([null, null], await TextsAsync(asha.Client, chat));
        Assert.Equal([null, null], await TextsAsync(bikash.Client, chat));
    }

    [Fact]
    public async Task InAGroupOnlyWhatAMemberReadsCountsAsync()
    {
        await using var people = ChatApi.People();
        people.Switches.On.Add(DiscoveryFeature.Activities);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var activity = await ActivitiesApi.PublishedAsync(people, asha.Client);
        await ActivitiesApi.JoinedAsync(bikash.Client, activity);
        await ActivitiesApi.JoinedAsync(chandra.Client, activity);
        var chat = await ActivitiesApi.ChatOfAsync(asha.Client, activity);
        await DoneAsync(BlockAsync(chandra.Client, bikash.Id));
        var own = IdOf(await WrittenAsync(asha.Client, chat, "From the host"));
        await WrittenAsync(bikash.Client, chat, "From somebody blocked");
        await people.DispatchAsync();
        await DoneAsync(DeleteAsync(asha.Client, chat, own));
        await people.DispatchAsync();
        Assert.Equal(0, await UnreadAsync(chandra, chat));
        Assert.DoesNotContain(await ItemsAsync(NotificationsAsync(chandra.Client)), IsAboutAMessage);
        Assert.Equal(1, await UnreadAsync(asha, chat));

        // The host cannot delete what a member wrote.
        var theirs = IdOf((await ItemsAsync(MessagesAsync(asha.Client, chat)))[1]!.AsObject());
        await RefusedAsync(DeleteAsync(asha.Client, chat, theirs), HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ChatApi.People();
        await AssertClosedAsync(people.Api, client => DeleteAsync(client, Guid.NewGuid(), Guid.NewGuid()), ChatScope);

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        var elsewhere = await OpenAsync(asha, stranger);
        var message = IdOf(await WrittenAsync(asha.Client, chat, "Mine"));
        foreach (var (client, place, id) in new[]
                 {
                     (bikash.Client, chat, message), (stranger.Client, chat, message),
                     (asha.Client, elsewhere, message), (asha.Client, chat, Guid.NewGuid())
                 })
        {
            await RefusedAsync(DeleteAsync(client, place, id), HttpStatusCode.NotFound, "not_found");
        }

        Assert.Equal(["Mine"], await TextsAsync(bikash.Client, chat));
        await DoneAsync(LeaveAsync(asha.Client, chat));
        await RefusedAsync(DeleteAsync(asha.Client, chat, message), HttpStatusCode.NotFound, "not_found");
        Assert.Equal(["Mine"], await TextsAsync(bikash.Client, chat));
    }

    private static Guid IdOf(JsonObject message) => message["messageId"]!.GetValue<Guid>();

    private static bool IsAboutAMessage(JsonNode? item) => item!["type"]!.GetValue<string>() == "message_received";

    private static async Task<int> UnreadAsync(Member member, Guid chat) =>
        (await ChatAsync(member.Client, chat))["unreadCount"]!.GetValue<int>();
}
