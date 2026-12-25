using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveActivityMember: the seat is free, and the person leaves the chat.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveActivityMemberTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var chat = await ChatOfAsync(bikash.Client, id);
        await DoneAsync(DecideAsync(asha.Client, id, bikash.Id, "remove"));
        await DoneAsync(DecideAsync(asha.Client, id, bikash.Id, "remove"));
        Assert.Equal(["activity_declined"], await ToldAsync(people, bikash.Client, id));
        await NotFoundAsync(ChatApi.GetAsync(bikash.Client, chat));
        await ConflictAsync(ActAsync(bikash.Client, id, "join"), "request_closed");
        Assert.Empty(await PeopleOfAsync(asha.Client, id, "accepted"));

        // An invitation is taken back without a word.
        await ConnectAsync(asha, chandra);
        await DoneAsync(InviteAsync(asha.Client, id, chandra.Id));
        await DoneAsync(DecideAsync(asha.Client, id, chandra.Id, "remove"));
        Assert.Empty(await ToldAsync(people, chandra.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => DecideAsync(client, Guid.NewGuid(), Guid.NewGuid(), "remove"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await JoinedAsync(chandra.Client, id);
        await NotFoundAsync(DecideAsync(bikash.Client, id, chandra.Id, "remove"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(3));
        using var late = await people.AgainAsync(asha);
        await ConflictAsync(DecideAsync(late.Client, id, bikash.Id, "remove"), "activity_closed");
    }
}
