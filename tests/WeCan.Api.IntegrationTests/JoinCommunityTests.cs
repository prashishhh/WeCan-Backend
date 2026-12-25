using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>JoinCommunity: a member at once, or a request that an admin answers.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class JoinCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var open = await OpenedByStaffAsync(people, asha.Client);
        Assert.Equal("accepted", await JoinedAsync(bikash.Client, open));
        Assert.Equal("accepted", await JoinedAsync(bikash.Client, open));
        Assert.Equal("accepted", await JoinedAsync(asha.Client, open));
        Assert.Equal("member", await CardAsync(bikash.Client, open, "role"));
        Assert.Equal("2", await CardAsync(chandra.Client, open, "members"));

        // Two requests give every admin one notification.
        var asked = await OpenedByStaffAsync(people, bikash.Client, ("joining", "approval"));
        Assert.Equal("pending", await JoinedAsync(asha.Client, asked));
        Assert.Equal("pending", await JoinedAsync(asha.Client, asked));
        Assert.Equal("pending", await JoinedAsync(chandra.Client, asked));
        Assert.Single(await ToldAsync(people, bikash.Client, asked), "community_requested");
    }

    [Fact]
    public async Task ARemovedPersonAlwaysAsksAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id));
        Assert.Equal("pending", await JoinedAsync(bikash.Client, id));

        // Taking the request back and asking anew does not open the door either.
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        Assert.Equal("pending", await JoinedAsync(bikash.Client, id));
        await DoneAsync(AnswerAsync(asha.Client, id, bikash.Id, "accept"));
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        Assert.Equal("accepted", await JoinedAsync(bikash.Client, id));
    }

    [Fact]
    public async Task EveryoneWhoJoinsAtOnceIsCountedOnceAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var guests = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => people.VisibleAsync()));
        var id = await OpenedByStaffAsync(people, asha.Client, ("joining", "approval"));
        await Task.WhenAll(guests.SelectMany(guest => new[] { JoinedAsync(guest.Client, id), JoinedAsync(guest.Client, id) }));
        Assert.Single(await ToldAsync(people, asha.Client, id), "community_requested");
        await Task.WhenAll(guests.SelectMany(guest => new[]
        {
            DoneAsync(AnswerAsync(asha.Client, id, guest.Id, "accept")),
            DoneAsync(AnswerAsync(asha.Client, id, guest.Id, "accept"))
        }));
        Assert.Equal("5", await CardAsync(asha.Client, id, "members"));
        Assert.DoesNotContain("community_requested", await ToldAsync(people, asha.Client, id));
        Array.ForEach(guests, guest => guest.Dispose());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "join"));
        var id = await OpenedByStaffAsync(people, asha.Client);
        using var hidden = await people.HiddenAsync();
        await ConflictAsync(ActAsync(hidden.Client, id, "join"), "profile_incomplete");
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id, ban: true));
        await NotFoundAsync(ActAsync(bikash.Client, id, "join"));
    }
}
