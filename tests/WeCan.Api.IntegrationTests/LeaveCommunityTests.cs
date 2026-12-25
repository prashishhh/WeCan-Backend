using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>LeaveCommunity: anyone goes when they like, an owner hands over first.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class LeaveCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client, ("joining", "approval"));
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        Assert.DoesNotContain("community_requested", await ToldAsync(people, asha.Client, id));
        Assert.Equal("left", await CardAsync(bikash.Client, id, "mine"));

        await JoinedAsync(chandra.Client, id);
        await DoneAsync(AnswerAsync(asha.Client, id, chandra.Id, "accept"));
        await ConflictAsync(ActAsync(asha.Client, id, "leave"), "owner_must_transfer");
        await DoneAsync(ActAsync(chandra.Client, id, "leave"));
        await RoleRequiredAsync(MembersAsync(chandra.Client, id, "?status=accepted"));

        // The last one closes the door.
        await DoneAsync(ActAsync(asha.Client, id, "leave"));
        Assert.Equal("closed", await CardAsync(asha.Client, id, "status"));
        await DoneAsync(ActAsync(asha.Client, id, "leave"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "leave"));
        var id = await OpenedByStaffAsync(people, asha.Client);
        await NotFoundAsync(ActAsync(bikash.Client, id, "leave"));
    }
}
