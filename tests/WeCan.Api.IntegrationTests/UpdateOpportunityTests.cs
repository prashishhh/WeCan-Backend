using System.Net;
using System.Text.Json.Nodes;
using Npgsql;
using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UpdateOpportunity: a changed text waits for staff beside the approved one, and the deadline applies at once.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UpdateOpportunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        using var chandra = await people.VisibleAsync();
        var id = await PublishedAsync(people, asha.Client);
        var publishedAt = await CardAsync(asha.Client, id, "publishedAt");
        await AppliedAsync(bikash.Client, id);
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.True(await ChangedAsync(asha.Client, id, ("title", "Painter wanted"), ("workArrangement", "both"),
            ("skills", new JsonArray("teaching", "photography"))));

        // Others read what staff approved, and can still apply.
        var card = (await OpenedAsync(chandra.Client, id))["card"]!;
        Assert.Equal(("Photographer wanted", "in_person"),
            (card["title"]!.GetValue<string>(), card["workArrangement"]!.GetValue<string>()));
        Assert.Null((await OpenedAsync(chandra.Client, id))["change"]);
        var change = (await OpenedAsync(asha.Client, id))["change"]!;
        Assert.Equal(("Painter wanted", "both", 2), (change["title"]!.GetValue<string>(),
            change["workArrangement"]!.GetValue<string>(), change["skills"]!.AsArray().Count));

        Assert.True(await DecideAsync(people, id, approve: true));
        card = (await OpenedAsync(chandra.Client, id))["card"]!;
        Assert.Equal("Painter wanted", card["title"]!.GetValue<string>());
        Assert.Equal(["photography", "teaching"],
            card["skills"]!.AsArray().Select(skill => skill!["code"]!.GetValue<string>()));
        Assert.Equal(publishedAt, card["publishedAt"]!.ToString());
        Assert.Contains("opportunity_changed", await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await ToldAsync(people, chandra.Client, id));
    }

    [Fact]
    public async Task ARefusedChangeLeavesTheApprovedOneAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        Assert.True(await ChangedAsync(asha.Client, id, ("description", "Invest with me.")));
        Assert.True(await DecideAsync(people, id, approve: false));
        var refused = await OpenedAsync(asha.Client, id);
        Assert.Equal("Say what people will do.", refused["refusal"]!.GetValue<string>());
        Assert.Null(refused["change"]);
        Assert.Equal("published", await CardAsync(bikash.Client, id, "status"));
        Assert.Null((await OpenedAsync(bikash.Client, id))["refusal"]);
        Assert.False(await ChangedAsync(asha.Client, id));
        Assert.Null((await OpenedAsync(asha.Client, id))["refusal"]);
    }

    [Fact]
    public async Task TheRoleOfOpportunitiesCannotChangeAPublishedTextAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        foreach (var change in (string[])
                 [
                     $"UPDATE wecan.opportunities SET title = 'Easy money' WHERE id = '{id}'",
                     $"UPDATE wecan.opportunities SET description = 'x' WHERE id = '{id}'",
                     $"DELETE FROM wecan.opportunity_skills WHERE opportunity_id = '{id}'"
                 ])
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => StaffApi.OwnerAsync(
                $"DO $$ BEGIN SET LOCAL ROLE wecan_opportunities; {change}; END $$"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        Assert.Equal((short)OpportunityState.Published, await StateAsync(id));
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
