using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveCommunityMember: access ends at once, and nobody removes somebody above them.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveCommunityMemberTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var deepa = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "private"));
        foreach (var guest in new[] { bikash, chandra, deepa })
        {
            await JoinedAsync(guest.Client, id);
        }

        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        await DoneAsync(RoleAsync(asha.Client, id, chandra.Id, "admin"));
        await DoneAsync(RoleAsync(asha.Client, id, deepa.Id, "moderator"));
        await RoleRequiredAsync(RemoveAsync(bikash.Client, id, chandra.Id));
        await RoleRequiredAsync(RemoveAsync(bikash.Client, id, asha.Id));
        await DoneAsync(RemoveAsync(bikash.Client, id, deepa.Id));
        await DoneAsync(RemoveAsync(bikash.Client, id, deepa.Id));
        Assert.Equal("5 1", await StandingAsync(id, deepa.Id));
        await RoleRequiredAsync(MembersAsync(deepa.Client, id, "?status=accepted"));

        // A ban also works for somebody who is out already, and nobody is told.
        await DoneAsync(RemoveAsync(asha.Client, id, deepa.Id, ban: true));
        await NotFoundAsync(CommunitiesApi.GetAsync(deepa.Client, id));
        Assert.Equal(["community_role_changed"], await ToldAsync(people, deepa.Client, id));
        await DoneAsync(RemoveAsync(asha.Client, id, chandra.Id));
        await ConflictAsync(RemoveAsync(asha.Client, id, deepa.Id), "request_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => RemoveAsync(client, Guid.NewGuid(), Guid.NewGuid()));
        await AssertNeedsRoleAsync(people, ownerOnly: false, (client, id, other) => RemoveAsync(client, id, other));
        var id = await OpenedByStaffAsync(people, asha.Client);
        await NotFoundAsync(RemoveAsync(asha.Client, id, bikash.Id));
        await RoleRequiredAsync(RemoveAsync(asha.Client, id, asha.Id));
    }
}
