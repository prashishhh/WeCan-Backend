using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>BrowseActivities: coming public activities, filtered, the soonest first.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BrowseActivitiesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var start = people.Api.Registration.Clock.GetUtcNow();
        const string Area = "np-humla-kharpunath";
        var later = await PublishedAsync(people, asha.Client, ("areaCode", Area), ("startsAt", start.AddDays(4)),
            ("endsAt", start.AddDays(5)));
        var soon = await PublishedAsync(people, asha.Client, ("areaCode", Area), ("category", "music"));
        await DraftedAsync(people, asha.Client, ("areaCode", Area));
        await PublishedAsync(people, asha.Client, ("areaCode", Area), ("visibility", "invite_only"));

        Assert.Equal([soon, later], await SeenAsync(bikash.Client, $"?area={Area}"));
        Assert.Equal([soon], await SeenAsync(bikash.Client, $"?area={Area}&category=music&category=sports"));
        var third = Uri.EscapeDataString(start.AddDays(3).ToString("O"));
        Assert.Equal([later], await SeenAsync(bikash.Client, $"?area={Area}&from={third}"));
        Assert.Equal([soon], await SeenAsync(bikash.Client, $"?area={Area}&to={third}"));

        using var first = await BrowseAsync(bikash.Client, $"?area={Area}&limit=1");
        var page = await AccountNamesApi.OkAsync(first);
        Assert.Equal(soon, page["items"]![0]!["activityId"]!.GetValue<Guid>());
        Assert.Equal([later], await SeenAsync(bikash.Client,
            $"?area={Area}&limit=1&cursor={page["nextCursor"]!.GetValue<string>()}"));
    }

    [Fact]
    public async Task AFullOneStaysAndAStartedOrCancelledOneLeavesAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        const string Area = "np-humla-sarkegad";
        var id = await PublishedAsync(people, asha.Client, ("areaCode", Area), ("capacity", 2));
        await JoinedAsync(bikash.Client, id);
        var card = Assert.Single(await ItemsAsync(BrowseAsync(chandra.Client, $"?area={Area}")))!;
        Assert.Equal(2, card["going"]!.GetValue<int>());
        Assert.Equal(2, card["capacity"]!.GetValue<int>());

        var cancelled = await PublishedAsync(people, asha.Client, ("areaCode", Area));
        await DoneAsync(ActAsync(asha.Client, cancelled, "cancel"));
        Assert.Equal([id], await SeenAsync(chandra.Client, $"?area={Area}"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        using var again = await people.AgainAsync(chandra);
        Assert.Empty(await SeenAsync(again.Client, $"?area={Area}"));
    }

    [Fact]
    public async Task ABlockHidesItBothWaysAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        const string Area = "np-humla-tajakot";
        await PublishedAsync(people, asha.Client, ("areaCode", Area));
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await DoneAsync(BlockAsync(chandra.Client, asha.Id));
        Assert.Empty(await SeenAsync(bikash.Client, $"?area={Area}"));
        Assert.Empty(await SeenAsync(chandra.Client, $"?area={Area}"));
        Assert.Single(await SeenAsync(asha.Client, $"?area={Area}"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => BrowseAsync(client));
        using var newcomer = await people.HiddenAsync();
        Assert.NotNull(await SeenAsync(newcomer.Client));
        foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=x", "?category=A!", "?area=A!",
            "?from=2027-01-05T00:00:00Z&to=2027-01-04T00:00:00Z" })
        {
            await RefusedAsync(BrowseAsync(newcomer.Client, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
