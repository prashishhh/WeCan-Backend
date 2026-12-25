using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>LeaveActivity: at any time before the end, also after a block.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class LeaveActivityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("capacity", 2));
        await JoinedAsync(bikash.Client, id);
        var chat = await ChatOfAsync(bikash.Client, id);
        await ConflictAsync(ActAsync(chandra.Client, id, "join"), "activity_full");
        await ConflictAsync(ChatApi.LeaveAsync(bikash.Client, chat), "leave_activity_first");
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await NotFoundAsync(ChatApi.GetAsync(bikash.Client, chat));
        await NotFoundAsync(ActivitiesApi.GetAsync(bikash.Client, id));
        Assert.Equal("accepted", await JoinedAsync(chandra.Client, id));
    }

    [Fact]
    public async Task ALeaverComesBackToTheSameChatAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var chat = await ChatOfAsync(bikash.Client, id);
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await ChatApi.WrittenAsync(asha.Client, chat, "Bring water.");
        Assert.Equal("accepted", await JoinedAsync(bikash.Client, id));
        Assert.Equal(["Bring water."], await ChatApi.TextsAsync(bikash.Client, chat));
        Assert.Equal(0, (await ChatApi.ChatAsync(bikash.Client, chat))["unreadCount"]!.GetValue<long>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "leave"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await ConflictAsync(ActAsync(asha.Client, id, "leave"), "host_cannot_leave");
        await NotFoundAsync(ActAsync(chandra.Client, id, "leave"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(3));
        using var late = await people.AgainAsync(bikash);
        await ConflictAsync(ActAsync(late.Client, id, "leave"), "activity_closed");
    }
}
