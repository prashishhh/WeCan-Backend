using System.Net;
using System.Net.Http.Json;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>MuteConversation: silence on the phone about one chat, which only the person who asked for it knows of.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class MuteConversationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var muted = await OpenAsync(asha, bikash);
        var other = await OpenAsync(chandra, bikash);
        await people.DispatchAsync();
        await people.SendAlertsAsync();
        await PhoneAsync(bikash.Client, "bikash-phone");
        Assert.False(await IsMutedAsync(bikash, muted));

        await DoneAsync(MuteAsync(bikash.Client, muted));
        await DoneAsync(MuteAsync(bikash.Client, muted));
        Assert.True(await IsMutedAsync(bikash, muted));
        Assert.False(await IsMutedAsync(bikash, other));
        Assert.False(await IsMutedAsync(asha, muted));
        Assert.Equal([muted], (await ItemsAsync(ListChatsAsync(bikash.Client)))
            .Where(item => item!["muted"]!.GetValue<bool>()).Select(item => item!["conversationId"]!.GetValue<Guid>()));

        // Only the phone is silent, and only about this chat.
        await WrittenAsync(asha.Client, muted, "Quiet");
        await WrittenAsync(chandra.Client, other, "Loud");
        await people.DispatchAsync();
        Assert.Equal(1, await people.SendAlertsAsync());
        Assert.Equal(other, Assert.Single(push.Received).SubjectId);
        Assert.Equal(0, await people.WaitingAsync());
        Assert.Equal(1, (await ChatAsync(bikash.Client, muted))["unreadCount"]!.GetValue<int>());
        Assert.Contains(await ItemsAsync(NotificationsAsync(bikash.Client)),
            item => item!["type"]!.GetValue<string>() == "message_received"
                && item["subjectId"]!.GetValue<Guid>() == muted);

        await DoneAsync(MuteAsync(bikash.Client, muted, muted: false));
        Assert.False(await IsMutedAsync(bikash, muted));
        await DoneAsync(ReadToAsync(bikash.Client, muted, 1));
        await WrittenAsync(asha.Client, muted, "Loud again");
        await people.DispatchAsync();
        Assert.Equal(1, await people.SendAlertsAsync());
        Assert.Equal(muted, push.Received[^1].SubjectId);
    }

    [Fact]
    public async Task ItCountsForWhatWaitsAndForTheEndOfQuietHoursAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await people.DispatchAsync();
        await people.SendAlertsAsync();
        await PhoneAsync(bikash.Client, "bikash-phone");
        await WrittenAsync(asha.Client, chat, "Waiting");
        await people.DispatchAsync();
        Assert.Equal(1, await people.WaitingAsync());
        await DoneAsync(MuteAsync(bikash.Client, chat));
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Equal(0, await people.WaitingAsync());

        // Held back in the night, and muted before its end: the summary has nothing to tell.
        await DoneAsync(MuteAsync(bikash.Client, chat, muted: false));
        await DoneAsync(ReadToAsync(bikash.Client, chat, 1));
        await DoneAsync(SaveQuietAsync(bikash.Client, Quiet()));
        await WrittenAsync(asha.Client, chat, "In the night");
        await people.DispatchAsync();
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Equal(1, await people.WaitingAsync());
        await DoneAsync(MuteAsync(bikash.Client, chat));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(75));
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Empty(push.Received);
        Assert.Equal(0, await people.WaitingAsync());
    }

    [Fact]
    public async Task AGroupChatIsMutedForOneMemberAndOnlyItsMessagesAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        people.Switches.On.Add(DiscoveryFeature.Activities);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var activity = await ActivitiesApi.PublishedAsync(people, asha.Client);
        await ActivitiesApi.JoinedAsync(bikash.Client, activity);
        await ActivitiesApi.JoinedAsync(chandra.Client, activity);
        var chat = await ActivitiesApi.ChatOfAsync(asha.Client, activity);
        await people.DispatchAsync();
        await people.SendAlertsAsync();
        await PhoneAsync(bikash.Client, "bikash-phone");
        await PhoneAsync(chandra.Client, "chandra-phone");
        await DoneAsync(MuteAsync(bikash.Client, chat));
        Assert.False(await IsMutedAsync(chandra, chat));

        await WrittenAsync(asha.Client, chat, "Hello all");
        await people.DispatchAsync();
        Assert.Equal(1, await people.SendAlertsAsync());
        Assert.Equal("chandra-phone", Assert.Single(push.Received).RegistrationId);

        // What happens to the plan itself is still told.
        await DoneAsync(ActivitiesApi.DecideAsync(asha.Client, activity, bikash.Id, "remove"));
        await people.DispatchAsync();
        Assert.Equal(1, await people.SendAlertsAsync());
        Assert.Equal(("bikash-phone", "activity_declined"), (push.Received[^1].RegistrationId, push.Received[^1].Type));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ChatApi.People();
        await AssertClosedAsync(people.Api, client => MuteAsync(client, Guid.NewGuid()), ChatScope);

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        foreach (var unknown in new[] { chat, Guid.NewGuid() })
        {
            using var foreign = await MuteAsync(stranger.Client, unknown);
            await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "not_found");
        }

        using var empty = await asha.Client.PutAsJsonAsync(new Uri($"{Conversations}/{chat}/mute", UriKind.Relative),
            new { });
        await AssertProblemAsync(empty, HttpStatusCode.BadRequest, "invalid_input");
        Assert.False(await IsMutedAsync(asha, chat));
        await DoneAsync(LeaveAsync(asha.Client, chat));
        using var left = await MuteAsync(asha.Client, chat);
        await AssertProblemAsync(left, HttpStatusCode.NotFound, "not_found");
    }

    private static async Task<bool> IsMutedAsync(Member member, Guid chat) =>
        (await ChatAsync(member.Client, chat))["muted"]!.GetValue<bool>();
}
