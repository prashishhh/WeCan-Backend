using Xunit;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>PublishOpportunity: staff check every listing, also of a publisher they know.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class PublishOpportunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(asha.Client);
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PublishAsync(asha.Client, id)));
        Assert.All(answers, answer => Assert.Equal("waiting_for_check", answer));
        Assert.Equal(1, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1", id));
        await NotFoundAsync(OpportunitiesApi.GetAsync(bikash.Client, id));
        await ConflictAsync(UpdateAsync(asha.Client, id, Listing()), "waiting_for_check");
        Assert.True(await DecideAsync(people, id, approve: true));
        Assert.Equal("published", await PublishAsync(asha.Client, id));

        // Without a deadline it closes 60 days after it went public.
        var card = (await OpenedAsync(bikash.Client, id))["card"]!;
        Assert.Equal("published", card["status"]!.GetValue<string>());
        Assert.False(card["isMine"]!.GetValue<bool>());
        Assert.Equal(TimeSpan.FromDays(60), card["closesAt"]!.GetValue<DateTimeOffset>()
            - card["publishedAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal("waiting_for_check", await PublishAsync(asha.Client, await DraftedAsync(asha.Client)));
    }

    [Fact]
    public async Task ARefusedOneCanBeSentAgainAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var id = await DraftedAsync(asha.Client);
        await PublishAsync(asha.Client, id);
        Assert.True(await DecideAsync(people, id, approve: false));
        var refused = await OpenedAsync(asha.Client, id);
        Assert.Equal("draft", refused["card"]!["status"]!.GetValue<string>());
        Assert.Equal("Say what people will do.", refused["refusal"]!.GetValue<string>());
        Assert.Equal("draft", await UpdatedAsync(asha.Client, id, ("description", "Take pictures of old houses.")));
        Assert.Equal("waiting_for_check", await PublishAsync(asha.Client, id));
        Assert.Null((await OpenedAsync(asha.Client, id))["refusal"]);
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1 AND decided_at IS NULL", id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "publish"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var closed = await DraftedAsync(asha.Client);
        await DoneAsync(ActAsync(asha.Client, closed, "close"));
        await ConflictAsync(ActAsync(asha.Client, closed, "publish"), "listing_closed");
        var id = await DraftedAsync(asha.Client,
            ("deadline", people.Api.Registration.Clock.GetUtcNow().AddMinutes(1)));
        await NotFoundAsync(ActAsync(bikash.Client, id, "publish"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        await ConflictAsync(ActAsync(asha.Client, id, "publish"), "deadline_passed");
        Assert.Equal("draft", await UpdatedAsync(asha.Client, id));

        // A draft can be written before staff approved a photo, and waits for that.
        await StaffApi.OwnerAsync("DELETE FROM wecan.media_files WHERE owner_id = $1", asha.Id);
        await ConflictAsync(ActAsync(asha.Client, id, "publish"), "profile_incomplete");
    }
}
