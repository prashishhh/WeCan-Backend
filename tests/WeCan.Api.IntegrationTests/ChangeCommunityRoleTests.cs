using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ChangeCommunityRole: only the owner gives and takes roles.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ChangeCommunityRoleTests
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
        await DoneAsync(AnswerAsync(asha.Client, id, bikash.Id, "accept"));
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "moderator"));
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        Assert.Equal("admin", await CardAsync(bikash.Client, id, "role"));
        Assert.Single(await ToldAsync(people, bikash.Client, id), "community_role_changed");

        // Somebody who stops answering requests is not told about them any more.
        await JoinedAsync(chandra.Client, id);
        Assert.Contains("community_requested", await ToldAsync(people, bikash.Client, id));
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "member"));
        Assert.DoesNotContain("community_requested", await ToldAsync(people, bikash.Client, id));
        await RoleRequiredAsync(MembersAsync(bikash.Client, id, "?status=pending"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => RoleAsync(client, Guid.NewGuid(), Guid.NewGuid(), "admin"));
        await AssertNeedsRoleAsync(people, ownerOnly: true, (client, id, other) => RoleAsync(client, id, other, "admin"));
        var id = await OpenedByStaffAsync(people, asha.Client);
        await NotFoundAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        await ConflictAsync(RoleAsync(asha.Client, id, asha.Id, "member"), "owner_must_transfer");
        await RefusedAsync(RoleAsync(asha.Client, id, bikash.Id, "owner"), HttpStatusCode.BadRequest, "invalid_input");
    }
}
