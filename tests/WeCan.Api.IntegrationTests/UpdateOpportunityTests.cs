using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UpdateOpportunity: a changed text goes to staff again, and the rest is public at once.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UpdateOpportunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var publishedAt = await CardAsync(asha.Client, id, "publishedAt");
        Assert.Equal("published", await UpdatedAsync(asha.Client, id, ("workArrangement", "both"),
            ("skills", new JsonArray("photography", "teaching"))));
        var card = (await OpenedAsync(bikash.Client, id))["card"]!;
        Assert.Equal("both", card["workArrangement"]!.GetValue<string>());
        Assert.Equal(["photography", "teaching"],
            card["skills"]!.AsArray().Select(skill => skill!["code"]!.GetValue<string>()));

        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal("waiting_for_check", await UpdatedAsync(asha.Client, id, ("title", "Painter wanted")));
        await NotFoundAsync(OpportunitiesApi.GetAsync(bikash.Client, id));
        Assert.Equal("waiting_for_check", await CardAsync(asha.Client, id, "status"));
        Assert.True(await DecideAsync(people, id, approve: true));
        Assert.Equal("Painter wanted", await CardAsync(bikash.Client, id, "title"));
        Assert.Equal(publishedAt, await CardAsync(bikash.Client, id, "publishedAt"));
    }

    [Fact]
    public async Task ARefusedChangeKeepsItOffTheListAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        Assert.Equal("waiting_for_check", await UpdatedAsync(asha.Client, id, ("description", "Invest with me.")));
        Assert.True(await DecideAsync(people, id, approve: false));
        await NotFoundAsync(OpportunitiesApi.GetAsync(bikash.Client, id));
        Assert.Equal("draft", await UpdatedAsync(asha.Client, id));
        Assert.Equal("waiting_for_check", await PublishAsync(asha.Client, id));
        Assert.True(await DecideAsync(people, id, approve: true));
        Assert.Equal("published", await CardAsync(bikash.Client, id, "status"));
    }

    [Fact]
    public async Task TheDatabaseItselfTakesAChangedTextOffTheListAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await StaffApi.OwnerAsync("UPDATE wecan.opportunities SET title = title WHERE id = $1", id);
        Assert.Equal((short)OpportunityState.Published, await StateAsync(id));
        await StaffApi.OwnerAsync("UPDATE wecan.opportunities SET title = 'Easy money' WHERE id = $1", id);
        Assert.Equal((short)OpportunityState.Waiting, await StateAsync(id));
    }

    [Fact]
    public async Task ADeadlineMovesTheEndAndItsReminderAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var deadline = people.Api.Registration.Clock.GetUtcNow().AddDays(5);
        Assert.Equal("published", await UpdatedAsync(asha.Client, id, ("deadline", deadline)));
        Assert.Equal(deadline.AddDays(-1), await StaffApi.OwnerScalarAsync<DateTime>(
            "SELECT reminder_at FROM wecan.opportunities WHERE id = $1", id), TimeSpan.FromMilliseconds(1));

        // The usual 60 days count from the first publication, so a later one needs a deadline.
        var clock = people.Api.Registration.Clock;
        Assert.Equal("published", await UpdatedAsync(asha.Client, id, ("deadline", clock.GetUtcNow().AddDays(100))));
        clock.Advance(TimeSpan.FromDays(61));
        using var again = await people.AgainAsync(asha);
        using var refused = await UpdateAsync(again.Client, id, Listing());
        Assert.Equal("deadline", (await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.BadRequest,
            "invalid_input"))["field"]!.GetValue<string>());
        Assert.Equal("published", await CardAsync(again.Client, id, "status"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => UpdateAsync(client, Guid.NewGuid(), Listing()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(asha.Client);
        await NotFoundAsync(UpdateAsync(bikash.Client, id, Listing()));
        await RefusedAsync(UpdateAsync(asha.Client, id, Listing(("title", ""))), HttpStatusCode.BadRequest,
            "invalid_input");
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        await ConflictAsync(UpdateAsync(asha.Client, id, Listing()), "listing_closed");
        var expired = await PublishedAsync(people, asha.Client,
            ("deadline", people.Api.Registration.Clock.GetUtcNow().AddMinutes(1)));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        await ConflictAsync(UpdateAsync(asha.Client, expired, Listing()), "listing_closed");
    }
}
