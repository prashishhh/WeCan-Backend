using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CancelActivity: everyone in it is told, and the chat closes a week later.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CancelActivityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var deepa = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("joining", "approval"));
        Assert.Equal("pending", await JoinedAsync(bikash.Client, id));
        await DoneAsync(DecideAsync(asha.Client, id, bikash.Id, "accept"));
        await JoinedAsync(chandra.Client, id);
        await ConnectAsync(asha, deepa);
        await DoneAsync(InviteAsync(asha.Client, id, deepa.Id));
        var chat = await ChatOfAsync(bikash.Client, id);
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));

        Assert.Contains("activity_cancelled", await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await ToldAsync(people, chandra.Client, id));
        Assert.Empty(await ToldAsync(people, deepa.Client, id));
        Assert.Empty(await ToldAsync(people, asha.Client, id));
        Assert.Equal((short)ActivityMemberState.Withdrawn, await MemberStateAsync(people, id, chandra.Id));
        Assert.Equal((short)ActivityMemberState.Withdrawn, await MemberStateAsync(people, id, deepa.Id));

        await ChatApi.WrittenAsync(bikash.Client, chat, "Another time then.");
        people.Api.Registration.Clock.Advance(ActivityRules.ChatStaysOpen);
        using var again = await people.AgainAsync(bikash);
        await ChatApi.AssertReadOnlyAsync(again.Client, chat);
        await DoneAsync(ChatApi.LeaveAsync(again.Client, chat));
    }

    [Fact]
    public async Task ARunningOneCanBeCancelledAndAFinishedOneNotAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2) + TimeSpan.FromHours(3));
        using var again = await people.AgainAsync(asha);
        await ConflictAsync(ActAsync(again.Client, id, "cancel"), "activity_closed");
        var running = await PublishedAsync(people, again.Client);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2) + TimeSpan.FromHours(1));
        using var later = await people.AgainAsync(asha);
        await DoneAsync(ActAsync(later.Client, running, "cancel"));
        Assert.Equal((short)ActivityState.Cancelled, await StateAsync(people, running));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "cancel"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await NotFoundAsync(ActAsync(bikash.Client, id, "cancel"));
    }
}
