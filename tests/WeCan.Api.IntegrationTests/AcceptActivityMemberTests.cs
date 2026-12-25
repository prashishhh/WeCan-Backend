using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AcceptActivityMember: a waiting person gets a free seat.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AcceptActivityMemberTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("joining", "approval"));
        await JoinedAsync(bikash.Client, id);
        Assert.Equal(["activity_requested"], await ToldAsync(people, asha.Client, id));
        await DoneAsync(DecideAsync(asha.Client, id, bikash.Id, "accept"));
        await DoneAsync(DecideAsync(asha.Client, id, bikash.Id, "accept"));
        Assert.Equal(["activity_accepted"], await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await ToldAsync(people, asha.Client, id));
        await ChatApi.WrittenAsync(bikash.Client, await ChatOfAsync(bikash.Client, id), "Thank you!");
    }

    [Fact]
    public async Task AWithdrawnRequestOrAFullGroupCannotBeAcceptedAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("joining", "approval"), ("capacity", 2));
        await JoinedAsync(bikash.Client, id);
        await JoinedAsync(chandra.Client, id);
        await DoneAsync(DecideAsync(asha.Client, id, bikash.Id, "accept"));
        await ConflictAsync(DecideAsync(asha.Client, id, chandra.Id, "accept"), "activity_full");
        await DoneAsync(ActAsync(chandra.Client, id, "leave"));
        await ConflictAsync(DecideAsync(asha.Client, id, chandra.Id, "accept"), "request_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => DecideAsync(client, Guid.NewGuid(), Guid.NewGuid(), "accept"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("joining", "approval"));
        await JoinedAsync(bikash.Client, id);
        await NotFoundAsync(DecideAsync(bikash.Client, id, bikash.Id, "accept"));
        await NotFoundAsync(DecideAsync(asha.Client, id, Guid.NewGuid(), "accept"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        using var late = await people.AgainAsync(asha);
        await ConflictAsync(DecideAsync(late.Client, id, bikash.Id, "accept"), "already_started");
    }
}
