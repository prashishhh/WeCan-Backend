using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SubmitCommunity: a draft goes to staff once and does not change meanwhile.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SubmitCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(asha.Client);
        await Task.WhenAll(DoneAsync(ActAsync(asha.Client, id, "publish")), DoneAsync(ActAsync(asha.Client, id, "publish")));
        Assert.Equal("waiting_for_check", await CardAsync(asha.Client, id, "status"));
        Assert.Equal(1, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1", id));
        await ConflictAsync(UpdateAsync(asha.Client, id, Plan()), "waiting_for_check");
        await ConflictAsync(InviteAsync(asha.Client, id, bikash.Id), "not_open");
        await NotFoundAsync(CommunitiesApi.GetAsync(bikash.Client, id));

        // Closing it takes the check back.
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1", id));
        await ConflictAsync(ActAsync(asha.Client, id, "publish"), "community_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "publish"));
        await AssertNeedsRoleAsync(people, ownerOnly: true, (client, id, _) => ActAsync(client, id, "publish"));
        var draft = await DraftedAsync(asha.Client);
        await StaffApi.OwnerAsync("""
            UPDATE wecan.media_files SET state = 4, position = NULL, removed_at = decided_at WHERE owner_id = $1
            """, asha.Id);
        await ConflictAsync(ActAsync(asha.Client, draft, "publish"), "profile_incomplete");
    }
}
