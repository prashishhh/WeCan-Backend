using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeclineActivityMember: the person is told and does not ask again.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeclineActivityMemberTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("joining", "approval"));
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(DecideAsync(asha.Client, id, bikash.Id, "decline"));
        await DoneAsync(DecideAsync(asha.Client, id, bikash.Id, "decline"));
        Assert.Equal(["activity_declined"], await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await ToldAsync(people, asha.Client, id));
        Assert.Equal("declined", (await OpenedAsync(bikash.Client, id))["card"]!["mine"]!.GetValue<string>());
        await ConflictAsync(ActAsync(bikash.Client, id, "join"), "request_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => DecideAsync(client, Guid.NewGuid(), Guid.NewGuid(), "decline"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await ConflictAsync(DecideAsync(asha.Client, id, bikash.Id, "decline"), "request_closed");
        await NotFoundAsync(DecideAsync(bikash.Client, id, bikash.Id, "decline"));
    }
}
