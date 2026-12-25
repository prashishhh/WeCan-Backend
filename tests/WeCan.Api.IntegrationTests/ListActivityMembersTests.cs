using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListActivityMembers: the group sees itself, and only the host sees who waits.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListActivityMembersTests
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
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await JoinedAsync(chandra.Client, id);
        Assert.Equal([chandra.Id, bikash.Id], await PeopleOfAsync(bikash.Client, id, "accepted"));
        var person = (await ItemsAsync(MembersAsync(asha.Client, id, "?status=accepted&limit=1")))[0]!["person"]!;
        Assert.NotNull(person["username"]);
        Assert.NotNull(person["photo"]!["small"]);
        using var first = await MembersAsync(asha.Client, id, "?status=accepted&limit=1");
        var cursor = (await AccountNamesApi.OkAsync(first))["nextCursor"]!.GetValue<string>();
        var second = Assert.Single(await ItemsAsync(MembersAsync(asha.Client, id,
            $"?status=accepted&limit=1&cursor={cursor}")))!;
        Assert.Equal(bikash.Id, second["person"]!["userId"]!.GetValue<Guid>());

        // A member who blocked another sees only the name of that person.
        await DoneAsync(BlockAsync(bikash.Client, chandra.Id));
        var hidden = (await ItemsAsync(MembersAsync(bikash.Client, id, "?status=accepted")))[0]!["person"]!;
        Assert.NotNull(hidden["displayName"]);
        Assert.Null(hidden["username"]);
        Assert.Null(hidden["photo"]);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => MembersAsync(client, Guid.NewGuid(), "?status=accepted"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await NotFoundAsync(MembersAsync(bikash.Client, id, "?status=accepted"));
        await JoinedAsync(bikash.Client, id);
        await NotFoundAsync(MembersAsync(bikash.Client, id, "?status=pending"));
        await NotFoundAsync(MembersAsync(bikash.Client, id, "?status=invited"));
        await NotFoundAsync(MembersAsync(chandra.Client, id, "?status=accepted"));
        Assert.Empty(await PeopleOfAsync(asha.Client, id, "pending"));
        foreach (var query in new[] { "", "?status=removed", "?status=accepted&limit=0" })
        {
            await RefusedAsync(MembersAsync(asha.Client, id, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
