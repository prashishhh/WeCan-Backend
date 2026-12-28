using Xunit;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetOpportunity: open to everyone while it is public, and to its publisher always.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetOpportunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var newcomer = await people.HiddenAsync();

        var id = await PublishedAsync(people, asha.Client);
        var opened = await OpenedAsync(newcomer.Client, id);
        Assert.StartsWith("We make a small book", opened["description"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(opened["refusal"]);
        Assert.Equal(asha.Id, opened["card"]!["publisher"]!["userId"]!.GetValue<Guid>());
        await SavedItemsApi.AssertShownAsync("opportunity", id, newcomer.Client, asha.Client, OpenedAsync);
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        await NotFoundAsync(OpportunitiesApi.GetAsync(newcomer.Client, id));
        Assert.Equal("closed", await CardAsync(asha.Client, id, "status"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => OpportunitiesApi.GetAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await NotFoundAsync(OpportunitiesApi.GetAsync(bikash.Client, Guid.NewGuid()));
        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await NotFoundAsync(OpportunitiesApi.GetAsync(bikash.Client, id));
        var brief = await PublishedAsync(people, asha.Client,
            ("deadline", people.Api.Registration.Clock.GetUtcNow().AddMinutes(1)));
        using var chandra = await people.VisibleAsync();
        Assert.Equal("published", await CardAsync(chandra.Client, brief, "status"));

        // The time counts, also before the job that ends it runs.
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        await NotFoundAsync(OpportunitiesApi.GetAsync(chandra.Client, brief));
    }
}
