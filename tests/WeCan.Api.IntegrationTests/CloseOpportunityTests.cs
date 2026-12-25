using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CloseOpportunity: the listing leaves the list for good.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CloseOpportunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        Assert.Equal((short)OpportunityState.Closed, await StateAsync(id));

        // One that staff look at can be taken back, and their check ends with it.
        var waiting = await DraftedAsync(asha.Client);
        await PublishAsync(asha.Client, waiting);
        await DoneAsync(ActAsync(asha.Client, waiting, "close"));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1", waiting));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "close"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await NotFoundAsync(ActAsync(bikash.Client, id, "close"));
        Assert.Equal((short)OpportunityState.Published, await StateAsync(id));
    }
}
