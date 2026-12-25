using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>JoinActivity: a seat at once or a request, and never more people than seats.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class JoinActivityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var open = await PublishedAsync(people, asha.Client);
        Assert.Equal("accepted", await JoinedAsync(bikash.Client, open));
        Assert.Equal("accepted", await JoinedAsync(bikash.Client, open));
        Assert.Equal([bikash.Id], await PeopleOfAsync(asha.Client, open, "accepted"));
        await ConflictAsync(ActAsync(asha.Client, open, "join"), "already_member");

        // Two requests give the host one notification.
        var asked = await PublishedAsync(people, asha.Client, ("joining", "approval"));
        Assert.Equal("pending", await JoinedAsync(bikash.Client, asked));
        Assert.Equal("pending", await JoinedAsync(bikash.Client, asked));
        Assert.Equal("pending", await JoinedAsync(chandra.Client, asked));
        Assert.Equal(["activity_requested"], await ToldAsync(people, asha.Client, asked));
        Assert.Equal(1, (await OpenedAsync(chandra.Client, asked))["card"]!["going"]!.GetValue<int>());
        Assert.Null((await OpenedAsync(chandra.Client, asked))["meetingPlace"]);
    }

    [Fact]
    public async Task TheLastSeatIsGivenOnceAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        var guests = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => people.VisibleAsync()));
        var id = await PublishedAsync(people, asha.Client, ("capacity", 3));
        var answers = await Task.WhenAll(guests.Select(guest => ActAsync(guest.Client, id, "join")));
        Assert.Equal(2, answers.Count(answer => answer.StatusCode == HttpStatusCode.OK));
        foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.OK))
        {
            await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.Conflict, "activity_full");
        }

        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal(2, (await PeopleOfAsync(asha.Client, id, "accepted")).Length);
        Array.ForEach(guests, guest => guest.Dispose());
    }

    [Fact]
    public async Task NobodyAsksWithoutEndAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("joining", "approval"));
        for (var round = 0; round < ActivityRules.RequestsPerActivity; round++)
        {
            Assert.Equal("pending", await JoinedAsync(bikash.Client, id));
            await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        }

        Assert.Empty(await ToldAsync(people, asha.Client, id));
        await ConflictAsync(ActAsync(bikash.Client, id, "join"), "request_closed");
    }

    [Fact]
    public async Task ABlockAlwaysWinsAgainstJoiningAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        var id = await PublishedAsync(people, asha.Client, ("joining", "approval"));
        for (var round = 0; round < 5; round++)
        {
            using var bikash = await people.VisibleAsync();
            var answers = await Task.WhenAll(ActAsync(bikash.Client, id, "join"),
                BlockAsync(asha.Client, bikash.Id));
            Assert.Equal(HttpStatusCode.NoContent, answers[1].StatusCode);
            Assert.True(answers[0].StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound);
            Array.ForEach(answers, answer => answer.Dispose());
        }

        Assert.Empty(await PeopleOfAsync(asha.Client, id, "pending"));
        Assert.Empty(await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "join"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await StaffApi.OwnerAsync("DELETE FROM wecan.media_files WHERE owner_id = $1", bikash.Id);
        await ConflictAsync(ActAsync(bikash.Client, id, "join"), "profile_incomplete");
        using var chandra = await people.VisibleAsync();
        await NotFoundAsync(ActAsync(chandra.Client,
            await PublishedAsync(people, asha.Client, ("visibility", "invite_only")), "join"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        using var late = await people.AgainAsync(chandra);
        await ConflictAsync(ActAsync(late.Client, id, "join"), "already_started");
    }
}
